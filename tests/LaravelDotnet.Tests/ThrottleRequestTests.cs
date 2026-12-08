using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LaravelDotnet.Cache;
using LaravelDotnet.Routing;
using LaravelDotnet.Tests.Cache;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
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

    [Fact]
    public async Task ConditionalLimitCountsOnlyMatchingResponsesAndReturnsConfiguredRejection()
    {
        var clock = new ManualClock();
        var store = new ArrayCacheStore(clock);
        var limiter = new RateLimiter(new(store));
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var calls = 0;
        app.MapLaravelGet("/lookup/{status}", (int status) =>
        {
            // Laravel's test checks both the counter and its timer inside the handler.
            Assert.DoesNotContain(store.All(), e => e.Value.ExpiresAt > clock.GetUtcNow());
            Interlocked.Increment(ref calls);
            return Results.StatusCode(status);
        }).WithLaravelThrottle(limiter, new HttpRateLimit("misses", 1, 60,
            CountWhen: response => response.StatusCode == 404,
            RejectionResponse: _ => Results.Text("ah ah ah", statusCode: 429)));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var ok = await client.GetAsync("/lookup/200");
        AssertHeaders(ok, 1, 1);
        Assert.Empty(store.All());
        using var missing = await client.GetAsync("/lookup/404");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        AssertHeaders(missing, 1, 0);
        clock.Advance(TimeSpan.FromSeconds(59));
        using var blocked = await client.GetAsync("/lookup/200");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal("ah ah ah", await blocked.Content.ReadAsStringAsync());
        Assert.Equal(TimeSpan.FromSeconds(1), blocked.Headers.RetryAfter?.Delta);
        clock.Advance(TimeSpan.FromSeconds(1));
        using var reopened = await client.GetAsync("/lookup/404");
        Assert.Equal(HttpStatusCode.NotFound, reopened.StatusCode);
        AssertHeaders(reopened, 1, 0);
        Assert.Equal(3, calls);
    }

    private static void AssertHeaders(HttpResponseMessage response, int limit, int remaining)
    {
        Assert.Equal(limit.ToString(), response.Headers.GetValues("X-RateLimit-Limit").Single());
        Assert.Equal(remaining.ToString(), response.Headers.GetValues("X-RateLimit-Remaining").Single());
    }
}
