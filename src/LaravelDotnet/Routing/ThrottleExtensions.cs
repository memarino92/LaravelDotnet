using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LaravelDotnet.Cache;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Routing;

public sealed record HttpRateLimit(string Name, int MaxAttempts, int DecaySeconds,
    Func<HttpContext, string>? PartitionBy = null, Func<HttpResponse, bool>? CountWhen = null,
    Func<HttpContext, IResult>? RejectionResponse = null);

public static class ThrottleExtensions
{
    public static RouteHandlerBuilder WithLaravelThrottle(this RouteHandlerBuilder route, RateLimiter limiter,
        params HttpRateLimit[] limits)
    {
        ArgumentNullException.ThrowIfNull(limiter);
        ArgumentNullException.ThrowIfNull(limits);
        if (limits.Length == 0) throw new ArgumentException("Provide at least one rate limit.", nameof(limits));
        var policies = limits.ToArray();
        foreach (var policy in policies)
        {
            ArgumentNullException.ThrowIfNull(policy);
            ArgumentException.ThrowIfNullOrEmpty(policy.Name);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(policy.MaxAttempts);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(policy.DecaySeconds);
        }

        // Wrap the endpoint so throttling also applies before request body binding and validation.
        route.Finally(endpoint =>
        {
            var next = endpoint.RequestDelegate!;
            endpoint.RequestDelegate = async context =>
            {
                var rules = policies.Select(p => (Policy: p, Window: new RateLimiter.Window(WindowKey(p, context),
                    p.MaxAttempts, p.DecaySeconds, p.CountWhen is not null))).DistinctBy(r => r.Window.Key).ToArray();
                var rejection = limiter.TryConsume(rules.Select(r => r.Window).ToArray());
                if (rejection is { } blocked)
                {
                    var policy = rules[blocked.Index].Policy;
                    var headers = context.Response.Headers;
                    headers.RetryAfter = blocked.RetryAfter.ToString(CultureInfo.InvariantCulture);
                    headers["X-RateLimit-Reset"] = blocked.ResetAt.ToString(CultureInfo.InvariantCulture);
                    SetBudgetHeaders(headers, policy.MaxAttempts, 0);
                    var response = policy.RejectionResponse?.Invoke(context)
                        ?? Results.Json(new { message = "Too Many Attempts." }, statusCode: StatusCodes.Status429TooManyRequests);
                    await response.ExecuteAsync(context);
                    return;
                }
                context.Response.OnStarting(() =>
                {
                    foreach (var (policy, window) in rules)
                    {
                        if (policy.CountWhen?.Invoke(context.Response) == true)
                            limiter.Hit(window.Key, window.Seconds);
                        SetBudgetHeaders(context.Response.Headers, window.Limit, limiter.Remaining(window.Key, window.Limit));
                    }
                    return Task.CompletedTask;
                });
                await next(context);
            };
        });
        return route;
    }

    private static void SetBudgetHeaders(IHeaderDictionary headers, int limit, long remaining)
    {
        if (long.TryParse(headers["X-RateLimit-Remaining"], CultureInfo.InvariantCulture, out var existing) && existing <= remaining)
            return;
        headers["X-RateLimit-Limit"] = limit.ToString(CultureInfo.InvariantCulture);
        headers["X-RateLimit-Remaining"] = remaining.ToString(CultureInfo.InvariantCulture);
    }

    private static string WindowKey(HttpRateLimit policy, HttpContext context)
    {
        var partition = policy.PartitionBy?.Invoke(context)
            ?? (context.User.Identity?.IsAuthenticated == true ? context.User.FindFirstValue(ClaimTypes.NameIdentifier) : null)
            ?? context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
        var key = FormattableString.Invariant($"{policy.MaxAttempts}:{policy.DecaySeconds}:{policy.Name.Length}:{policy.Name}{partition}");
        return "throttle:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }
}
