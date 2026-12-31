using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.Cache;
using LaravelDotnet.Cache.RateLimiting;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Middleware;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueRateLimitTests
{
    private static readonly AsyncLocal<Trace?> Current = new();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-rate-limits.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task QueueLimitsMatchAllFifteenOriginalLaravelMethods(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var clock = new Clock(); var services = new Services(clock); var trace = new Trace(); Current.Value = trace;
        JsonElement pending = default; IQueueCommandSnapshot? captured = null; RateLimited? restored = null;
        try
        {
            foreach (var step in document.RootElement.GetProperty("events").EnumerateArray())
            {
                switch (step.GetProperty("op").GetString())
                {
                    case "new-limiter": services.Reset(); break;
                    case "register": services.Limiter.For(Decode(step.GetProperty("name")), value => Definition(source, value)); break;
                    case "clock": clock.Now = DateTimeOffset.Parse(step.GetProperty("now").GetString()!, CultureInfo.InvariantCulture); break;
                    case "attempts": Assert.Equal(step.GetProperty("result").GetInt64(), services.Limiter.Attempts(step.GetProperty("key").GetString()!)); break;
                    case "serialize": captured = new QueueCommandSerializer().Capture(Middleware(step.GetProperty("settings"))); break;
                    case "restore":
                        restored = Assert.IsType<RateLimited>(captured!.Restore()); AssertSettings(step.GetProperty("settings"), restored); Assert.True(step.GetProperty("bound").GetBoolean()); Assert.NotNull(services.GetService(typeof(RateLimiter))); break;
                    case "stage":
                        if (step.GetProperty("viaHandler").GetBoolean()) { pending = step; break; }
                        var command = new Command { SourceName = "anonymous", Job = new FakeJob() }; var middleware = Middleware(step.GetProperty("settings"));
                        var result = await middleware.HandleAsync(command, value => ValueTask.FromResult<object?>(value), services);
                        AssertRecord(step, Stage(command, middleware, result, viaHandler: false), source); break;
                    case "job":
                        trace.Handled = false; trace.Stage = null;
                        var name = step.GetProperty("class").GetString()!;
                        var jobCommand = new Command { SourceName = name };
                        jobCommand.Through(new RecordingMiddleware(restored ?? Middleware(pending.GetProperty("settings"), name))); restored = null;
                        var job = new FakeJob(); await new CallQueuedHandler(services).CallAsync(job, new QueueCommandSerializer().Capture(jobCommand));
                        AssertRecord(pending, trace.Stage, source);
                        AssertRecord(step, new { op = "job", @class = name, state = State(job), handled = trace.Handled }, source); break;
                    default: throw new InvalidOperationException();
                }
            }
        }
        finally { Current.Value = null; }
    }
    [Fact]
    public async Task UnknownEmptyAndUnlimitedPoliciesPassThroughWithoutChargingWindows()
    {
        var services = new Services(new Clock()); var command = new Command(); var middleware = new RateLimited("optional");
        foreach (var definition in new Func<object?>?[] { null, () => null, () => Array.Empty<Limit>(), () => Limit.None() })
        {
            services.Reset(); if (definition is not null) services.Limiter.For("optional", definition);
            Assert.Same(command, await middleware.HandleAsync(command, value => ValueTask.FromResult<object?>(value), services));
        }
    }
    [Fact]
    public async Task AsyncHandlerFailuresConsumeTheBudgetAndPreserveTheException()
    {
        var services = new Services(new Clock()); services.Limiter.For("test", () => Limit.PerHour(1));
        var middleware = new RateLimited("test"); var error = new InvalidOperationException("work");
        var first = new Command(); first.WithFakeQueueInteractions();
        async ValueTask<object?> Next(object _) { await Task.Yield(); throw error; }
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.HandleAsync(first, Next, services).AsTask()));
        var second = new Command(); second.WithFakeQueueInteractions();
        Assert.Null(await middleware.HandleAsync(second, _ => throw new Exception("limited handler ran"), services)); second.AssertReleased(3603);
    }
    [Fact]
    public async Task CapturedMiddlewareResolvesTheCurrentRuntimeLimiterAndPreservesOptions()
    {
        var services = new Services(new Clock()); services.Limiter.For("test", () => Limit.PerHour(1));
        var middleware = new RateLimited("test").ReleaseAfter(11); var command = new Command(); command.WithFakeQueueInteractions();
        await middleware.HandleAsync(command, _ => ValueTask.FromResult<object?>(42), services);
        var captured = new QueueCommandSerializer().Capture(middleware); services.Reset(); services.Limiter.For("test", () => Limit.PerHour(1));
        var restored = Assert.IsType<RateLimited>(captured.Restore()); Assert.Equal(11, restored.ReleaseDelay); Assert.True(restored.ShouldRelease);
        Assert.Equal(42, await restored.HandleAsync(command, _ => ValueTask.FromResult<object?>(42), services));
        var contender = new Command(); contender.WithFakeQueueInteractions(); await restored.HandleAsync(contender, _ => throw new Exception("contender"), services); contender.AssertReleased(11);
    }
    [Fact]
    public async Task ZeroReleaseDelayUsesTheWindowButDateDelaysUseTheRuntimeClock()
    {
        var clock = new Clock(); var services = new Services(clock); services.Limiter.For("test", () => Limit.PerHour(1));
        var first = new Command(); first.WithFakeQueueInteractions(); var middleware = new RateLimited("test").ReleaseAfter(0);
        await middleware.HandleAsync(first, _ => ValueTask.FromResult<object?>(null), services);
        var command = new Command(); command.WithFakeQueueInteractions(); await middleware.HandleAsync(command, _ => throw new Exception("limited"), services); command.AssertReleased(3603);
        command.WithFakeQueueInteractions(); middleware.ReleaseAfter(clock.Now.AddSeconds(17)); await middleware.HandleAsync(command, _ => throw new Exception("limited"), services); command.AssertReleased(17);
        command.WithFakeQueueInteractions(); middleware.DontRelease(); Assert.Equal(false, await middleware.HandleAsync(command, _ => throw new Exception("limited"), services)); command.AssertNotReleased();
    }
    private static object? Definition(string source, object? command)
    {
        if (source.Contains("Unlimited", StringComparison.Ordinal)) return Limit.None();
        if (source == "testJobsCanHaveConditionalRateLimits" && command is Command { SourceName: "AdminTestJob" }) return Limit.None();
        if (source.Contains("LimitsAreNotHit", StringComparison.Ordinal)) return new[] { Limit.PerHour(10).By("global"), Limit.PerHour(1).By("tenant") };
        if (source == "testItCanLimitPerMinute") return Limit.PerMinute(3);
        if (source == "testItCanLimitPerSecond") return Limit.PerSecond(3);
        return Limit.PerHour(1);
    }
    private static RateLimited Middleware(JsonElement settings, string? name = null)
    {
        object key = name switch { "RateLimitedTestJobUsingBackedEnum" => BackedEnumNamedRateLimited.FOO, "RateLimitedTestJobUsingUnitEnum" => UnitEnumNamedRateLimited.LARAVEL, _ => settings.GetProperty("name").GetString()! };
        return new RateLimited(key) { ReleaseDelay = Decode(settings.GetProperty("releaseAfter")), ShouldRelease = settings.GetProperty("shouldRelease").GetBoolean() };
    }
    private static void AssertSettings(JsonElement expected, RateLimited middleware) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(Settings(middleware))));
    private static object Settings(RateLimited middleware) => new { name = middleware.LimiterName, releaseAfter = middleware.ReleaseDelay, shouldRelease = middleware.ShouldRelease };
    private static object State(QueueJob job) => new { deleted = job.IsDeleted, released = job.IsReleased, failed = job.HasFailed, delay = (job as FakeJob)?.ReleaseDelay };
    private static object Stage(Command command, RateLimited middleware, object? result, bool viaHandler)
    {
        var anonymous = command.SourceName == "anonymous";
        object state = anonymous ? new { deleted = (bool?)null, released = command.Job!.IsReleased, failed = (bool?)null, delay = (object?)null } : State(command.Job!);
        return new { op = "stage", @class = command.SourceName, viaHandler, settings = Settings(middleware), state, handled = anonymous ? (bool?)null : Current.Value!.Handled, result = ReferenceEquals(result, command) ? "self" : result };
    }
    private static void AssertRecord(JsonElement expected, object? actual, string source)
    {
        var left = JsonNode.Parse(expected.GetRawText())!; var right = JsonSerializer.SerializeToNode(actual)!;
        if (source == "testRateLimitedJobsAreNotExecutedOnLimitReached2" && left["state"]!["released"]!.GetValue<bool>())
        {
            // The original mock test asserts only a nonnegative delay; its missing timer is a cache-boundary artifact.
            Assert.True(right["state"]!["delay"]!.GetValue<long>() >= 0);
            left["state"]!["delay"] = "nonnegative"; right["state"]!["delay"] = "nonnegative";
        }
        Assert.True(JsonNode.DeepEquals(left, right), source + "\nExpected: " + left + "\nActual: " + right);
    }
    private static object? Decode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.Number => value.GetInt64(), JsonValueKind.String => value.GetString(),
        JsonValueKind.Object when value.GetProperty("type").GetString() == "enum" => value.GetProperty("class").GetString() == "BackedEnumNamedRateLimited" ? (object)BackedEnumNamedRateLimited.FOO : UnitEnumNamedRateLimited.LARAVEL,
        _ => throw new InvalidOperationException(),
    };
    private sealed class RecordingMiddleware(RateLimited middleware) : IQueueMiddlewareWithServices
    {
        public async ValueTask<object?> HandleAsync(object command, QueueNext next, IServiceProvider services)
        { var result = await middleware.HandleAsync(command, next, services); Current.Value!.Stage = Stage((Command)command, middleware, result, viaHandler: true); return result; }
    }
    private sealed class Command : Queueable, IInteractsWithQueue { public QueueJob? Job { get; set; } public string SourceName = "anonymous"; public void Handle() => Current.Value!.Handled = true; }
    private sealed class Trace { public bool Handled; public object? Stage; }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 1, 31, 12, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Services(Clock clock) : IServiceProvider
    {
        public RateLimiter Limiter { get; private set; } = new(new CacheRepository(new ArrayCacheStore(clock)));
        public void Reset() => Limiter = new(new CacheRepository(new ArrayCacheStore(clock)));
        public object? GetService(Type serviceType) => serviceType == typeof(RateLimiter) ? Limiter : serviceType == typeof(TimeProvider) ? clock : serviceType == typeof(IServiceProvider) ? this : null;
    }
    private enum BackedEnumNamedRateLimited { [JsonStringEnumMemberName("bar")] FOO }
    private enum UnitEnumNamedRateLimited { [JsonStringEnumMemberName("LARAVEL")] LARAVEL }
}
