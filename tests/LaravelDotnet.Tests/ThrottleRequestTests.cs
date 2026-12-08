using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LaravelDotnet.Cache;
using LaravelDotnet.Routing;
using LaravelDotnet.Tests.Cache;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace LaravelDotnet.Tests;

// Laravel tests/Integration/Http/ThrottleRequestsTest.php
public class ThrottleRequestTests
{
    [Fact]
    public async Task CombinedLimitsReopenAtTheDeadlineAndOnlyAcceptedCallsConsumeOtherBudgets()
    {
        var clock = new ManualClock();
        var limiter = new RateLimiter(new(new(clock)));
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        int calls = 0;
        app.MapLaravelGet("/jobs/{tenant}", (string tenant) => Interlocked.Increment(ref calls))
            .WithLaravelThrottle(limiter,
                new("jobs", 2, 2, ctx => (string)ctx.Request.RouteValues["tenant"]!),
                new("jobs", 3, 60, ctx => (string)ctx.Request.RouteValues["tenant"]!));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var first = await client.GetAsync("/jobs/alice");
        AssertHeaders(first, 2, 1);
        Assert.Null(first.Headers.RetryAfter);
        using var second = await client.GetAsync("/jobs/alice");
        AssertHeaders(second, 2, 0);
        using var third = await client.GetAsync("/jobs/alice");
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        AssertHeaders(third, 2, 0);
        Assert.Equal(TimeSpan.FromSeconds(2), third.Headers.RetryAfter?.Delta);
        Assert.Equal("2", third.Headers.GetValues("X-RateLimit-Reset").Single());
        Assert.Equal("Too Many Attempts.", (await third.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("message").GetString());
        using var independent = await client.GetAsync("/jobs/bob");
        Assert.Equal(HttpStatusCode.OK, independent.StatusCode);
        clock.Advance(TimeSpan.FromSeconds(2));
        using var reopened = await client.GetAsync("/jobs/alice");
        Assert.Equal(HttpStatusCode.OK, reopened.StatusCode);
        AssertHeaders(reopened, 3, 0);
        using var minute = await client.GetAsync("/jobs/alice");
        Assert.Equal(HttpStatusCode.TooManyRequests, minute.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(58), minute.Headers.RetryAfter?.Delta);
        Assert.Equal(4, calls);
    }

    [Fact]
    public async Task ConcurrentHttpRequestsCannotOverspendTheSameBudget()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var limiter = new RateLimiter(new(new(new ManualClock())));
        app.MapLaravelGet("/download", () => "ok").WithLaravelThrottle(limiter, new HttpRateLimit("download", 3, 60));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var statuses = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
        {
            using var response = await client.GetAsync("/download");
            return response.StatusCode;
        }));
        Assert.Equal(3, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(9, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }

    private static void AssertHeaders(HttpResponseMessage response, int limit, int remaining)
    {
        Assert.Equal(limit.ToString(), response.Headers.GetValues("X-RateLimit-Limit").Single());
        Assert.Equal(remaining.ToString(), response.Headers.GetValues("X-RateLimit-Remaining").Single());
    }
}
