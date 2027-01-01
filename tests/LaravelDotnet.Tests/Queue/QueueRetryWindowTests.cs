using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;

namespace LaravelDotnet.Tests.Queue;

public class QueueRetryWindowTests
{
    public static IEnumerable<object[]> NativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-retry-windows.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(NativeCases))]
    public void OriginalRetryWindowAssertionsReplay(string source, string json)
    {
        var queue = new NullQueue(new Clock()); var assertions = new List<object?[]>();
        void Same(object? value) => assertions.Add(["same", value]);
        switch (source)
        {
            case "testJobExpirationIsCalculatedFromTheAttribute": Same(queue.GetJobExpiration(new TimedJob())); break;
            case "testAttributeAcceptsMinutesAndHours": foreach (var attribute in new[] { new RetryForAttribute(90), new RetryForAttribute(seconds: 90), new RetryForAttribute(minutes: 10), new RetryForAttribute(hours: 10), new RetryForAttribute(seconds: 30, minutes: 30, hours: 1) }) Same(attribute.Seconds); break;
            case "testJobExpirationIsCalculatedFromNamedUnits": Same(queue.GetJobExpiration(new MinutesJob())); Same(queue.GetJobExpiration(new HoursJob())); break;
            case "testJobExpirationIsInheritedFromAParentClassAttribute": Same(queue.GetJobExpiration(new ChildJob())); break;
            case "testRetryUntilMethodTakesPrecedenceOverTheAttribute": Same(queue.GetJobExpiration(new MethodJob())); break;
            case "testRetryUntilPropertyTakesPrecedenceOverTheAttribute": Same(queue.GetJobExpiration(new TimedJob { RetryUntil = 1234567890L })); break;
            case "testJobExpirationIsNullWithoutTheAttribute": Assert.Null(queue.GetJobExpiration(new object())); assertions.Add(["null", true]); break;
            case "testQueuedListenerUsesTheAttribute":
                var recording = new RecordingQueue(); using (var root = new ServiceCollection().AddTransient<RetryListener>().AddSingleton<TimeProvider>(new Clock()).AddLaravelQueues(options => { options.AddConnection("recording", _ => recording); options.DefaultConnection = "recording"; }).AddLaravelEvents(events => events.Listen<RetryMessage, RetryListener>()).BuildServiceProvider(validateScopes: true))
                {
                    using var scope = root.CreateScope(); scope.ServiceProvider.GetRequiredService<EventDispatcher>().DispatchEvent(new RetryMessage());
                    Assert.Equal(1767225690L, Assert.IsType<QueuedEventListener<RetryMessage, RetryListener>>(Assert.Single(recording.Commands)).RetryUntil); assertions.Add(["true", true]);
                }
                break;
            default: throw new InvalidOperationException(source);
        }
        using var expected = JsonDocument.Parse(json); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.RootElement.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
    }

    [Fact]
    public void RetryWindowsUseTheQueueClockAndExplicitDeadlinesTakePrecedence()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var clock = new Clock(); var queue = new SyncQueue(services, clock: clock);
        Assert.Equal(1767225690L, queue.GetJobExpiration(new TimedJob())); Assert.Equal(1767225690L, queue.GetJobExpiration(new ChildJob()));
        Assert.Equal(1767225605L, queue.GetJobExpiration(new MethodJob())); Assert.Null(queue.GetJobExpiration(new NullMethodJob()));
        Assert.Equal(1767225601L, queue.GetJobExpiration(new OverrideJob())); Assert.Equal(1767225600L, queue.GetJobExpiration(new ZeroJob())); Assert.Equal(1767225599L, queue.GetJobExpiration(new NegativeJob()));
        Assert.Equal(0L, queue.GetJobExpiration(new TimedJob { RetryUntil = 0L })); Assert.Null(queue.GetJobExpiration(new object()));
        Assert.Equal(1767229200L, queue.GetJobExpiration(new TimedJob { RetryUntil = clock.Now.AddHours(1) }));
        clock.Now = clock.Now.AddMinutes(1); Assert.Equal(1767225750L, queue.GetJobExpiration(new TimedJob()));
    }

    [Fact]
    public void NamedUnitsComposeAndStoredDeadlinesDoNotMoveWithTheConsumerClock()
    {
        Assert.Equal(5430, new RetryForAttribute(seconds: 30, minutes: 30, hours: 1).Seconds);
        Assert.Throws<OverflowException>(() => new RetryForAttribute(hours: long.MaxValue));
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var clock = new Clock();
        var queue = new DatabaseQueue(db, codec: new RegisteredQueueCommandCodec().RegisterJson<TimedJob>("timed"), clock: clock); queue.CreateRepository(); queue.PushCommand(new TimedJob());
        clock.Now = clock.Now.AddSeconds(30); Assert.Equal(1767225690L, Assert.IsType<DatabaseJob>(queue.Pop()).RetryUntil);
    }

    [Fact]
    public async Task WorkerRetriesPastAttemptBudgetUntilTheCapturedWindowExpires()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var clock = new Clock(); var recorder = new Recorder(); var reporter = new Reporter();
        using var root = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddSingleton(recorder).AddSingleton<IQueueExceptionReporter>(reporter)
            .AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<FailingJob>("retry-window")).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); queue.PushCommand(new FailingJob());
        var worker = provider.GetRequiredService<Worker>(); var options = new WorkerOptions { MaxTries = 1, Sleep = 0 };
        var first = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default", options)); Assert.True(first.IsReleased); Assert.False(first.HasFailed);
        clock.Now = clock.Now.AddSeconds(89); var second = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default", options)); Assert.Equal(2, second.Attempts); Assert.True(second.IsReleased); Assert.False(second.HasFailed);
        clock.Now = clock.Now.AddSeconds(1); var expired = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default", options)); Assert.True(expired.HasFailed); Assert.True(expired.IsDeleted); Assert.Equal(3, recorder.Calls); Assert.Equal(0, queue.Size());
        Assert.Equal(3, reporter.Errors.Count); Assert.All(reporter.Errors, error => Assert.IsType<ApplicationException>(error));
    }

    [Fact]
    public void SyncPayloadUsesTheSameAbsoluteDeadlineAsDirectCalculation()
    {
        var clock = new Clock(); using var services = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddLaravelSyncQueue().BuildServiceProvider(); long? deadline = null;
        services.GetRequiredService<EventDispatcher>().Listen<LaravelDotnet.Queue.Events.JobProcessing>(value => deadline = value.Job.RetryUntil);
        services.GetRequiredService<SyncQueue>().Push(new SyncJob()); Assert.Equal(1767225690L, deadline);
    }

    [RetryFor(90)] public class TimedJob { public object? RetryUntil { get; set; } }
    public sealed class ChildJob : TimedJob;
    [RetryFor(1)] public sealed class OverrideJob : TimedJob;
    [RetryFor(0)] public sealed class ZeroJob;
    [RetryFor(-1)] public sealed class NegativeJob;
    [RetryFor(minutes: 10)] public sealed class MinutesJob;
    [RetryFor(hours: 4)] public sealed class HoursJob;
    [RetryFor(90)] public sealed class SyncJob { public void Handle() { } }
    [RetryFor(90)] public sealed class FailingJob { public void Handle(Recorder recorder) { recorder.Calls++; throw new ApplicationException("retry"); } }
    public sealed class Recorder { public int Calls; }
    private sealed class Reporter : IQueueExceptionReporter { public List<Exception> Errors { get; } = []; public void Report(Exception error) => Errors.Add(error); }
    [RetryFor(90)] public sealed class MethodJob { public long RetryUntil() => 1767225605L; }
    [RetryFor(90)] public sealed class NullMethodJob { public object? RetryUntil() => null; }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    public sealed class RetryMessage;
    [RetryFor(90)] public sealed class RetryListener : IShouldQueue, IEventListener<RetryMessage> { public object? Handle(RetryMessage message) => throw new InvalidOperationException(); }
    private sealed class RecordingQueue : IQueue
    {
        public List<object> Commands { get; } = [];
        public object? Push(object command, string? queue = null) { Commands.Add(command); return null; }
        public object? Later(object delay, object command, string? queue = null) => Push(command, queue);
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) { foreach (var command in commands) Push(command, queue); }
    }
}
