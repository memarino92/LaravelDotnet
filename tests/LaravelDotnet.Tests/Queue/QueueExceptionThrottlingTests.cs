using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Middleware;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueExceptionThrottlingTests
{
    private static readonly AsyncLocal<Trace?> Current = new();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-exception-throttling.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task ThrottlingMatchesAllOriginalLaravelCasesAndPortableKeys(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        if (source == "portable-class-key") { Assert.Equal(row.GetProperty("result").GetString(), new ThrottlesExceptions().GetKey(new DirectCommand())); return; }
        if (source == "key-option-values")
        {
            var middleware = new ThrottlesExceptions().By(row.GetProperty("key").GetString()).WithPrefix("custom:");
            if (row.GetProperty("byJob").GetBoolean()) middleware.ByJob();
            Assert.Equal(row.GetProperty("result").GetString(), middleware.GetKey(new AwareDisplayCommand { Job = new UuidJob() })); return;
        }
        var clock = new Clock(); var trace = new Trace(); Current.Value = trace; var services = new Services(clock, trace);
        JsonElement pending = default; ThrottlesExceptions? last = null; object? lastCommand = null; var expectedReports = new List<string>();
        try
        {
            foreach (var step in row.GetProperty("events").EnumerateArray())
            {
                switch (step.GetProperty("op").GetString())
                {
                    case "new-limiter": services.Reset(); break;
                    case "clock": clock.Now = DateTimeOffset.Parse(step.GetProperty("now").GetString()!, CultureInfo.InvariantCulture); break;
                    case "fake-reports": trace.Reports.Clear(); expectedReports.Clear(); break;
                    case "report": expectedReports.Add(step.GetProperty("class").GetString()!); break;
                    case "attempts":
                        Assert.Equal(step.GetProperty("result").GetInt64(), services.Limiter.Attempts(last!.GetKey(lastCommand!)));
                        AssertJson(step.GetProperty("descriptor"), Descriptor(last, lastCommand!)); break;
                    case "stage":
                        if (step.GetProperty("viaHandler").GetBoolean()) { pending = step; break; }
                        var configuration = Config.From(step); last = configuration.Build();
                        var direct = step.GetProperty("descriptor").GetProperty("mode").GetString() == "display" ? new DisplayCommand() : new DirectCommand();
                        direct.SourceName = configuration.SourceName; lastCommand = direct; trace.BackoffError = null;
                        Exception? nextError = null; Exception? error = null; object? result = null;
                        try { result = await last.HandleAsync(direct, _ => { direct.Handled = true; nextError = new RuntimeException("Whoops!"); throw nextError; }, services); }
                        catch (Exception failure) { error = failure; }
                        AssertJson(step, Stage(last, direct, configuration, result, error, nextError, false)); Assert.Equal(expectedReports, trace.Reports); break;
                    case "job":
                        trace.Handled = false; trace.Stage = null; trace.BackoffError = null;
                        var config = Config.From(pending); var command = new TestCommand { SourceName = config.SourceName }; var wrapper = new RecordingThrottle(config);
                        command.Through(wrapper); var job = new FakeJob();
                        await new CallQueuedHandler(services).CallAsync(job, new QueueCommandSerializer().Capture(command));
                        last = wrapper.Subject; lastCommand = command;
                        AssertJson(pending, trace.Stage); AssertJson(step, new { op = "job", @class = command.SourceName, state = State(job), handled = trace.Handled });
                        Assert.Equal(expectedReports, trace.Reports); break;
                    default: throw new InvalidOperationException();
                }
            }
        }
        finally { Current.Value = null; }
    }
    [Fact]
    public async Task AsyncBackoffAndFiltersReceiveTheOriginalErrorAndRuntimeLimiter()
    {
        var trace = new Trace(); var services = new Services(new Clock(), trace); var command = new AwareDisplayCommand { Job = new FakeJob() }; var error = new RuntimeException("work");
        var middleware = new ThrottlesExceptions().By("async").When((caught, limiter) => { Assert.Same(error, caught); Assert.Same(services.Limiter, limiter); return true; }).Backoff(caught => { Assert.Same(error, caught); return 2; });
        async ValueTask<object?> Next(object _) { await Task.Yield(); throw error; }
        Assert.Null(await middleware.HandleAsync(command, Next, services)); command.AssertReleased(120);
        Assert.Equal(1, services.Limiter.Attempts(middleware.GetKey(command)));
        command.WithFakeQueueInteractions(); middleware.When((_, _) => false);
        Assert.Same(error, await Assert.ThrowsAsync<RuntimeException>(() => middleware.HandleAsync(command, Next, services).AsTask())); command.AssertNotReleased();
    }
    [Fact]
    public async Task ReportingPrecedesDeleteAndDeletePrecedesFailWithoutChargingAWindow()
    {
        var trace = new Trace(); var services = new Services(new Clock(), trace); var command = new AwareDisplayCommand { Job = new FakeJob() }; var order = new List<string>();
        var middleware = new ThrottlesExceptions().By("rules").Report((_, _) => { order.Add("report"); return true; })
            .DeleteWhen(error => { order.Add("delete"); return true; }).FailWhen(error => { order.Add("fail"); return true; });
        await middleware.HandleAsync(command, _ => throw new RuntimeException("work"), services);
        Assert.Equal(new[] { "report", "delete" }, order); Assert.Single(trace.Reports); command.AssertDeleted().AssertNotFailed(); Assert.Equal(0, services.Limiter.Attempts(middleware.GetKey(command)));
    }
    [Fact]
    public async Task CapturedConfigurationUsesRuntimeServicesAndRetainsRuleDelegates()
    {
        var trace = new Trace(); var services = new Services(new Clock(), trace); var command = new AwareDisplayCommand { Job = new FakeJob() };
        var middleware = new ThrottlesExceptions(1, 60).By("captured").Backoff(1).Report().FailWhen(typeof(InvalidOperationException));
        var restored = Assert.IsType<ThrottlesExceptions>(new QueueCommandSerializer().Capture(middleware).Restore());
        var error = new RuntimeException("work"); await restored.HandleAsync(command, _ => throw error, services); command.AssertReleased(60); Assert.Single(trace.Reports);
        services.Reset(); command.WithFakeQueueInteractions(); var terminal = new InvalidOperationException("terminal");
        await restored.HandleAsync(command, _ => throw terminal, services); command.AssertFailedWith(terminal).AssertNotReleased();
    }
    [Fact]
    public void ByJobRequiresContextAndTheDefaultReporterUsesRegisteredLogging()
    {
        Assert.Throws<InvalidOperationException>(() => new ThrottlesExceptions().ByJob().GetKey(new DirectCommand()));
        var logger = new RecordingLogger(); using var services = new ServiceCollection().AddSingleton<ILoggerFactory>(new LoggerFactory([logger])).AddLaravelSyncQueue().BuildServiceProvider();
        var error = new RuntimeException("logged"); services.GetRequiredService<IQueueExceptionReporter>().Report(error); Assert.Same(error, logger.Error);
    }
    private static object State(QueueJob job) => new { deleted = job.IsDeleted, released = job.IsReleased, failed = job.HasFailed, delay = (job as FakeJob)?.ReleaseDelay, failedWith = (job as FakeJob)?.FailedWith?.GetType().Name };
    private static object Descriptor(ThrottlesExceptions subject, object command)
    {
        var name = command is TestCommand queued ? queued.SourceName : ((DirectCommand)command).SourceName;
        return new { prefix = subject.Prefix, mode = subject.Key is not null and not "" and not "0" ? "explicit" : subject.UseJobUuid ? "uuid" : command is DisplayCommand ? "display" : "class", value = subject.Key is not null and not "" and not "0" ? subject.Key : subject.UseJobUuid ? (command as IInteractsWithQueue)?.Job?.Uuid : command is DisplayCommand display ? display.DisplayName() : name };
    }
    private static object Stage(ThrottlesExceptions subject, object command, Config config, object? result, Exception? error, Exception? nextError, bool viaHandler)
    {
        var direct = command as DirectCommand;
        object state = direct is null ? State(((IInteractsWithQueue)command).Job!) : new { deleted = (bool?)null, released = config.HasReleased ? (bool?)direct.Released : null, failed = (bool?)null, delay = config.HasDelay ? direct.ReleaseDelay : null, failedWith = (string?)null };
        return new { op = "stage", @class = config.SourceName, viaHandler, settings = config.Settings(subject), descriptor = Descriptor(subject, command), state,
            handled = direct is null ? (bool?)Current.Value!.Handled : config.HasHandled ? direct.Handled : (bool?)null,
            result = ReferenceEquals(result, command) ? "self" : result, error = error?.GetType().Name,
            reportDecision = config.ReportEnabled && nextError is not null ? (bool?)config.ReportAllowed : null,
            backoffSame = Current.Value!.BackoffError is { } backoffError ? (bool?)ReferenceEquals(backoffError, nextError) : null };
    }
    private static void AssertJson(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + expected + "\nActual: " + JsonSerializer.Serialize(actual));
    private sealed class Config
    {
        public string SourceName = ""; public long MaxAttempts, DecaySeconds, Backoff; public string? Key; public string Prefix = "";
        public bool ByJob, CallbackBackoff, ReportEnabled, ReportAllowed, WhenEnabled, HasReleased, HasHandled, HasDelay; public int Deletes, Fails;
        public static Config From(JsonElement step)
        {
            var settings = step.GetProperty("settings"); return new()
            {
                SourceName = step.GetProperty("class").GetString()!, MaxAttempts = settings.GetProperty("maxAttempts").GetInt64(), DecaySeconds = settings.GetProperty("decaySeconds").GetInt64(),
                Key = settings.GetProperty("key").GetString(), Prefix = settings.GetProperty("prefix").GetString()!, ByJob = settings.GetProperty("byJob").GetBoolean(),
                CallbackBackoff = settings.GetProperty("backoff").ValueKind == JsonValueKind.String, Backoff = settings.GetProperty("backoff").ValueKind == JsonValueKind.Number ? settings.GetProperty("backoff").GetInt64() : 0,
                ReportEnabled = settings.GetProperty("report").GetBoolean(), ReportAllowed = step.GetProperty("reportDecision").ValueKind == JsonValueKind.True,
                WhenEnabled = settings.GetProperty("when").GetBoolean(), Deletes = settings.GetProperty("deleteRules").GetInt32(), Fails = settings.GetProperty("failRules").GetInt32(),
                HasReleased = step.GetProperty("state").GetProperty("released").ValueKind != JsonValueKind.Null,
                HasHandled = step.GetProperty("handled").ValueKind != JsonValueKind.Null, HasDelay = step.GetProperty("state").GetProperty("delay").ValueKind != JsonValueKind.Null,
            };
        }
        public ThrottlesExceptions Build()
        {
            var subject = new ThrottlesExceptions(MaxAttempts, DecaySeconds).By(Key).WithPrefix(Prefix); if (ByJob) subject.ByJob();
            if (CallbackBackoff) subject.Backoff(error => { Current.Value!.BackoffError = error; return 5; }); else subject.Backoff(Backoff);
            if (ReportEnabled) { var allowed = ReportAllowed; subject.Report((_, _) => allowed); }
            if (WhenEnabled) subject.When((_, _) => true);
            for (var i = 0; i < Deletes; i++) subject.DeleteWhen(typeof(Exception)); for (var i = 0; i < Fails; i++) subject.FailWhen(typeof(Exception)); return subject;
        }
        public object Settings(ThrottlesExceptions subject) => new { maxAttempts = subject.MaxAttempts, decaySeconds = subject.DecaySeconds, key = subject.Key, prefix = subject.Prefix, byJob = subject.UseJobUuid, backoff = CallbackBackoff ? (object)"callback" : subject.RetryAfterMinutes, when = WhenEnabled, report = ReportEnabled, deleteRules = Deletes, failRules = Fails };
    }
    private sealed class RecordingThrottle : IQueueMiddlewareWithServices
    {
        public readonly ThrottlesExceptions Subject; private readonly Config config;
        public RecordingThrottle(Config config) { this.config = config; Subject = config.Build(); }
        public async ValueTask<object?> HandleAsync(object command, QueueNext next, IServiceProvider services)
        {
            Exception? nextError = null; var result = await Subject.HandleAsync(command, async value => { try { return await next(value); } catch (Exception error) { nextError = error; throw; } }, services);
            Current.Value!.Stage = Stage(Subject, command, config, result, null, nextError, true); return result;
        }
    }
    private sealed class TestCommand : Queueable, IInteractsWithQueue
    {
        public QueueJob? Job { get; set; } public string SourceName = "";
        public void Handle() { Current.Value!.Handled = true; if (SourceName != "CircuitBreakerSuccessfulJob") throw new Exception(); }
    }
    private class DirectCommand
    {
        public string SourceName = ""; public bool Released, Handled; public object? ReleaseDelay;
        public object Release(object? delay = null) { Released = true; ReleaseDelay = delay; return this; }
    }
    private sealed class DisplayCommand : DirectCommand { public string DisplayName() => "App\\Actions\\ThrottlesExceptionsTestAction"; }
    private sealed class AwareDisplayCommand : IInteractsWithQueue { public QueueJob? Job { get; set; } public string DisplayName() => "portable-display"; }
    private sealed class UuidJob : FakeJob { public override Dictionary<string, object?> Payload => new() { ["uuid"] = "job-id" }; }
    private sealed class RuntimeException(string message) : Exception(message);
    private sealed class Trace : IQueueExceptionReporter { public bool Handled; public object? Stage; public Exception? BackoffError; public List<string> Reports = []; public void Report(Exception error) => Reports.Add(error.GetType().Name); }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 1, 31, 12, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Services(Clock clock, Trace trace) : IServiceProvider
    {
        public RateLimiter Limiter { get; private set; } = new(new CacheRepository(new ArrayCacheStore(clock))); public void Reset() => Limiter = new(new CacheRepository(new ArrayCacheStore(clock)));
        public object? GetService(Type type) => type == typeof(RateLimiter) ? Limiter : type == typeof(TimeProvider) ? clock : type == typeof(IQueueExceptionReporter) ? trace : type == typeof(IServiceProvider) ? this : null;
    }
    private sealed class RecordingLogger : ILoggerProvider, ILogger
    {
        public Exception? Error; public ILogger CreateLogger(string categoryName) => this; public void Dispose() { } public bool IsEnabled(LogLevel logLevel) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Error = exception;
    }
}
