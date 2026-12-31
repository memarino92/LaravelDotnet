using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Cache;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue.Middleware;

public sealed class WithoutOverlapping : IQueueMiddlewareWithServices
{
    public string Key { get; set; }
    public object? ReleaseDelay { get; set; }
    public long ExpiresAfter { get; set; }
    public string Prefix { get; set; } = "laravel-queue-overlap:";
    public bool ShareKey { get; set; }
    public WithoutOverlapping(object? key = null, long releaseAfter = 0, long expiresAfter = 0)
        : this(key, (object)releaseAfter, expiresAfter) { }
    public WithoutOverlapping(object? key, object? releaseAfter, object? expiresAfter, TimeProvider? clock = null)
    { Key = QueueOption.Optional(key) ?? ""; ReleaseDelay = releaseAfter; ExpiresAfter = SecondsUntil(expiresAfter, clock); }
    public WithoutOverlapping ReleaseAfter(object? delay) { ReleaseDelay = delay; return this; }
    public WithoutOverlapping DontRelease() { ReleaseDelay = null; return this; }
    public WithoutOverlapping ExpireAfter(object? delay, TimeProvider? clock = null) { ExpiresAfter = SecondsUntil(delay, clock); return this; }
    public WithoutOverlapping WithPrefix(string prefix) { ArgumentNullException.ThrowIfNull(prefix); Prefix = prefix; return this; }
    public WithoutOverlapping Shared() { ShareKey = true; return this; }
    public string GetLockKey(object command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (ShareKey) return Prefix + Key;
        var name = command.GetType().FullName ?? command.GetType().Name;
        if (command.GetType().GetMethod("DisplayName", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes) is { } method)
        {
            object? display;
            try { display = method.Invoke(command, null); }
            catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
            name = Str.Of(DataString.Read(display, false)!).Hash("xxh128").Value();
        }
        return Prefix + name + ":" + Key;
    }
    public async ValueTask<object?> HandleAsync(object command, QueueNext next, IServiceProvider services)
    {
        var lease = services.GetRequiredService<ArrayCacheStore>().Lock(GetLockKey(command), TimeSpan.FromSeconds(ExpiresAfter));
        if (lease.Acquire())
        {
            try { await next(command).ConfigureAwait(false); }
            finally { lease.Release(); }
        }
        else if (ReleaseDelay is not null)
        {
            if (command is not IInteractsWithQueue job) throw new InvalidOperationException("WithoutOverlapping requires IInteractsWithQueue to release a contending job.");
            job.Release(ReleaseDelay, services.GetService<TimeProvider>());
        }
        return null;
    }
    private static long SecondsUntil(object? delay, TimeProvider? clock)
    {
        clock ??= TimeProvider.System;
        if (delay is DateTime date) delay = new DateTimeOffset(date);
        if (delay is TimeSpan duration) delay = clock.GetUtcNow() + duration;
        if (delay is CalendarInterval interval)
        {
            var parts = new (long Value, string Unit)[] { (interval.Years, "years"), (interval.Months, "months"), (interval.Days, "days"), (interval.Hours, "hours"), (interval.Minutes, "minutes"), (interval.Seconds, "seconds") };
            var text = string.Join(" ", parts.Where(part => part.Value != 0).Select(part => checked(part.Value * (interval.Invert ? -1 : 1)).ToString(CultureInfo.InvariantCulture) + " " + part.Unit));
            var previous = Date.SetTimeProvider(clock);
            try { delay = Date.Parse(text.Length == 0 ? "0 seconds" : text).AddTicks(checked(interval.Microseconds * 10 * (interval.Invert ? -1 : 1))); }
            finally { Date.SetTimeProvider(previous); }
        }
        return delay is DateTimeOffset instant ? Math.Max(0, instant.ToUnixTimeSeconds() - clock.GetUtcNow().ToUnixTimeSeconds()) : DataNumber.Integer(delay, 0, false) ?? 0;
    }
}
