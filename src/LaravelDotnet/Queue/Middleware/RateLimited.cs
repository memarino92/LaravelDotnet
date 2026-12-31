using LaravelDotnet.Cache;
using LaravelDotnet.Cache.RateLimiting;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue.Middleware;

public sealed class RateLimited(object? limiterName) : IQueueMiddlewareWithServices
{
    public string LimiterName { get; set; } = QueueOption.Optional(limiterName) ?? "";
    public object? ReleaseDelay { get; set; }
    public bool ShouldRelease { get; set; } = true;
    public RateLimited ReleaseAfter(object? delay) { ReleaseDelay = delay; return this; }
    public RateLimited DontRelease() { ShouldRelease = false; return this; }
    public async ValueTask<object?> HandleAsync(object command, QueueNext next, IServiceProvider services)
    {
        var limiter = services.GetRequiredService<RateLimiter>();
        if (limiter.Limiter(LimiterName) is not { } policy) return await next(command).ConfigureAwait(false);
        var response = policy(command);
        if (response is Unlimited) return await next(command).ConfigureAwait(false);
        var limits = response switch
        {
            null => [], Limit limit => new[] { limit }, IEnumerable<Limit> values => values.ToArray(),
            _ => throw new InvalidOperationException("A named queue rate-limit policy must return a Limit, limit collection, Unlimited or null."),
        };
        var windows = limits.Select(limit => (Key: Str.Of(LimiterName + DataString.Read(limit.Key, false)).Hash("md5").Value(), Limit: limit)).ToArray();
        foreach (var window in windows)
        {
            if (!limiter.TooManyAttempts(window.Key, window.Limit.MaxAttempts)) continue;
            if (!ShouldRelease) return false;
            if (command is not IInteractsWithQueue job) throw new InvalidOperationException("RateLimited requires IInteractsWithQueue to release a limited job.");
            job.Release(Arr.Truthy(ReleaseDelay) ? ReleaseDelay : limiter.AvailableIn(window.Key) + 3, services.GetService<TimeProvider>());
            return null;
        }
        foreach (var window in windows) limiter.Hit(window.Key, window.Limit.DecaySeconds);
        return await next(command).ConfigureAwait(false);
    }
}
