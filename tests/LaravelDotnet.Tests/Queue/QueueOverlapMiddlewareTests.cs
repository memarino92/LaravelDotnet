using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Middleware;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueOverlapMiddlewareTests
{
    private static readonly AsyncLocal<Trace?> Current = new();
    private const string NativePrefix = "Illuminate\\Tests\\Integration\\Queue\\";
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-overlap-middleware.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task OverlapMatchesAllOriginalLaravelMethodsAndNativeExpiry(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var clock = new Clock();
        if (source == "expiry-values")
        {
            var middleware = new WithoutOverlapping("expiry", 0, Decode(row.GetProperty("expiry")), clock);
            Assert.Equal(row.GetProperty("seconds").GetInt64(), middleware.ExpiresAfter);
            Assert.Same(middleware, middleware.ExpireAfter(Decode(row.GetProperty("expiry")), clock));
            Assert.Equal(row.GetProperty("seconds").GetInt64(), middleware.ExpiresAfter); return;
        }
        var store = new ArrayCacheStore(clock); using var services = new ServiceCollection().AddSingleton(store).AddSingleton<TimeProvider>(clock).BuildServiceProvider();
        Current.Value = new Trace();
        foreach (var step in row.GetProperty("events").EnumerateArray())
        {
            switch (step.GetProperty("op").GetString())
            {
                case "key":
                    var settings = step.GetProperty("settings");
                    var middleware = new WithoutOverlapping(Decode(step.GetProperty("inputKey")), Decode(settings.GetProperty("releaseAfter")), settings.GetProperty("expiresAfter").GetInt64(), clock)
                        .WithPrefix(settings.GetProperty("prefix").GetString()!);
                    if (settings.GetProperty("shareKey").GetBoolean()) middleware.Shared();
                    var command = Command(step.GetProperty("class").GetString()!);
                    Assert.Equal(step.GetProperty("result").GetString(), NativeKey(middleware.GetLockKey(command))); break;
                case "cache-acquire":
                    Assert.Equal(step.GetProperty("result").GetBoolean(), store.Lock(ClrKey(step.GetProperty("key").GetString()!), TimeSpan.FromSeconds(step.GetProperty("seconds").GetDouble())).Acquire()); break;
                case "handle":
                    var job = new FakeJob(); Exception? error = null;
                    try { await new CallQueuedHandler(services).CallAsync(job, new QueueCommandSerializer().Capture(Command(step.GetProperty("class").GetString()!))); }
                    catch (Exception failure) { error = failure; }
                    var state = step.GetProperty("state");
                    Assert.Equal(state.GetProperty("deleted").GetBoolean(), job.IsDeleted); Assert.Equal(state.GetProperty("released").GetBoolean(), job.IsReleased);
                    Assert.Equal(state.GetProperty("failed").GetBoolean(), job.HasFailed); Assert.Equal(Decode(state.GetProperty("delay")), job.ReleaseDelay);
                    Assert.Equal(step.GetProperty("handled").GetBoolean(), Current.Value!.Handled); Assert.Equal(step.GetProperty("error").GetString(), error?.GetType().Name); break;
                default: throw new InvalidOperationException();
            }
        }
    }
    [Fact]
    public async Task AsyncOwnershipSurvivesContentionAndDoesNotReleaseAReplacementLease()
    {
        var clock = new Clock(); var store = new ArrayCacheStore(clock); using var services = new ServiceCollection().AddSingleton(store).BuildServiceProvider();
        var first = new OverlappingTestJob(); first.WithFakeQueueInteractions(); var second = new OverlappingTestJob(); second.WithFakeQueueInteractions();
        var middleware = new WithoutOverlapping("shared").Shared().ExpireAfter(5, clock);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = middleware.HandleAsync(first, async _ => { started.SetResult(); await finish.Task; return 42; }, services).AsTask();
        await started.Task;
        await middleware.HandleAsync(second, _ => throw new InvalidOperationException("contender executed"), services); second.AssertReleased(0);
        clock.Now += TimeSpan.FromSeconds(6);
        var replacement = store.Lock(middleware.GetLockKey(second), TimeSpan.FromSeconds(20)); Assert.True(replacement.Acquire());
        finish.SetResult(); Assert.Null(await pending);
        Assert.False(store.Lock(middleware.GetLockKey(second)).Acquire()); Assert.True(replacement.Release());
    }
    [Fact]
    public async Task ContendingDatesUseTheRuntimeClockAndDontReleaseKeepsTheJobUntouched()
    {
        var clock = new Clock(); var store = new ArrayCacheStore(clock); using var services = new ServiceCollection().AddSingleton(store).AddSingleton<TimeProvider>(clock).BuildServiceProvider();
        var command = new OverlappingTestJob(); command.WithFakeQueueInteractions(); var middleware = new WithoutOverlapping("key").ReleaseAfter(clock.Now.AddSeconds(30));
        var held = store.Lock(middleware.GetLockKey(command)); Assert.True(held.Acquire());
        await middleware.HandleAsync(command, _ => throw new Exception("next"), services); command.AssertReleased(30);
        command.WithFakeQueueInteractions(); middleware.DontRelease(); await middleware.HandleAsync(command, _ => throw new Exception("next"), services); command.AssertNotReleased().AssertNotDeleted();
    }
    [Fact]
    public async Task AsyncExceptionsReleaseTheLeaseAndSharedKeysBypassDisplayNames()
    {
        var store = new ArrayCacheStore(); using var services = new ServiceCollection().AddSingleton(store).BuildServiceProvider();
        var middleware = new WithoutOverlapping("key").Shared(); var command = new ThrowingDisplayNameJob(); var error = new InvalidOperationException("work");
        Assert.Equal("laravel-queue-overlap:key", middleware.GetLockKey(command));
        async ValueTask<object?> Next(object _) { await Task.Yield(); throw error; }
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.HandleAsync(command, Next, services).AsTask()));
        Assert.True(store.Lock(middleware.GetLockKey(command)).Acquire());
    }
    private static object Command(string name) => Activator.CreateInstance(typeof(QueueOverlapMiddlewareTests).GetNestedType(name, BindingFlags.NonPublic)!, nonPublic: true)!;
    private static IEnumerable<Type> JobTypes => typeof(QueueOverlapMiddlewareTests).GetNestedTypes(BindingFlags.NonPublic).Where(type => typeof(OverlappingTestJob).IsAssignableFrom(type));
    private static string NativeKey(string key) { foreach (var type in JobTypes) key = key.Replace(type.FullName + ":", NativePrefix + type.Name + ":", StringComparison.Ordinal); return key; }
    private static string ClrKey(string key) { foreach (var type in JobTypes) key = key.Replace(NativePrefix + type.Name + ":", type.FullName + ":", StringComparison.Ordinal); return key; }
    private static object? Decode(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind == JsonValueKind.String) return value.GetString();
        if (value.ValueKind == JsonValueKind.Number) return value.TryGetInt64(out var integer) ? (object)integer : value.GetDouble();
        return value.GetProperty("type").GetString() switch
        {
            "date" => DateTimeOffset.Parse(value.GetProperty("value").GetString()!, CultureInfo.InvariantCulture),
            "enum" => value.GetProperty("class").GetString() == "UnitCategory" ? (object)UnitCategory.unit : BackedCategory.backed,
            "interval" => new LaravelDotnet.Support.CalendarInterval(value.GetProperty("years").GetInt64(), value.GetProperty("months").GetInt64(), value.GetProperty("days").GetInt64(), value.GetProperty("hours").GetInt64(), value.GetProperty("minutes").GetInt64(), value.GetProperty("seconds").GetInt64(), value.GetProperty("microseconds").GetInt64(), value.GetProperty("invert").GetBoolean()),
            _ => throw new InvalidOperationException(),
        };
    }
    private class OverlappingTestJob : Queueable, IInteractsWithQueue, IQueueMiddlewareProvider
    {
        public QueueJob? Job { get; set; } public virtual IEnumerable<object?> GetMiddleware() => [new WithoutOverlapping()]; public virtual void Handle() => Current.Value!.Handled = true;
    }
    private sealed class SkipOverlappingTestJob : OverlappingTestJob { public override IEnumerable<object?> GetMiddleware() => [new WithoutOverlapping().DontRelease()]; }
    private sealed class FailedOverlappingTestJob : OverlappingTestJob { public override void Handle() { Current.Value!.Handled = true; throw new Exception(); } }
    private class OverlappingTestJobWithSharedKeyOne : OverlappingTestJob { public override IEnumerable<object?> GetMiddleware() => [new WithoutOverlapping().Shared()]; }
    private sealed class OverlappingTestJobWithSharedKeyTwo : OverlappingTestJobWithSharedKeyOne { }
    private sealed class OverlappingTestJobWithDisplayName : OverlappingTestJob { public string DisplayName() => "App\\Actions\\WithoutOverlappingTestAction"; }
    private sealed class ThrowingDisplayNameJob { public string DisplayName() => throw new Exception("display"); }
    private enum UnitCategory { [JsonStringEnumMemberName("unit")] unit }
    private enum BackedCategory { [JsonStringEnumMemberName("backed")] backed }
    [Fact]
    public void CapturedSettingsUseTheRuntimeStoreRatherThanCopyingItsLocks()
    {
        var store = new ArrayCacheStore(); using var services = new ServiceCollection().AddSingleton(store).AddLaravelSyncQueue().BuildServiceProvider();
        var jobs = new List<QueueJob>(); services.GetRequiredService<LaravelDotnet.Events.EventDispatcher>().Listen<LaravelDotnet.Queue.Events.JobProcessed>(value => jobs.Add(value.Job));
        var command = new CapturedCommand(); command.Through(new WithoutOverlapping("captured").Shared());
        var held = store.Lock("laravel-queue-overlap:captured"); Assert.True(held.Acquire()); Current.Value = new Trace();
        try
        {
            var queue = services.GetRequiredService<SyncQueue>(); queue.Push(command); Assert.False(Current.Value.Handled); Assert.True(jobs[0].IsReleased);
            Assert.True(held.Release()); queue.Push(command); Assert.True(Current.Value.Handled); Assert.True(jobs[1].IsDeleted);
        }
        finally { Current.Value = null; }
    }
    private sealed class CapturedCommand : Queueable, IInteractsWithQueue { public QueueJob? Job { get; set; } public void Handle() => Current.Value!.Handled = true; }
    private sealed class Trace { public bool Handled; }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.Parse("2026-01-31T12:00:00.500000+00:00", CultureInfo.InvariantCulture);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
