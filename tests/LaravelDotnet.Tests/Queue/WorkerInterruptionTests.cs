using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class WorkerInterruptionTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-worker.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (row.TryGetProperty("phase", out var phase) && phase.GetString() == "interruption") yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalNotificationAssertionsReplay(string source, string expected)
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var emitted = new List<JobInterrupted>(); events.Listen<JobInterrupted>(value => emitted.Add(value));
        var worker = new Worker(services, new QueueManager(services), events, new Reporter()); var command = new Interruptible(); var job = new SignalJob(command); worker.CurrentJob = job; worker.NotifyJobOfSignal(15); var assertions = new List<object?[]>();
        if (source == "testInterruptibleJobIsNotifiedOnSignal") assertions.Add(["same", command.Signal]);
        else { Assert.Single(emitted); assertions.Add(["same", emitted.Count]); Assert.Contains(emitted, value => value.ConnectionName == "default" && ReferenceEquals(value.Job, job) && value.Signal == 15); assertions.Add(["true", true]); }
        Assert.Equal(1, job.GetterCalls); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
    }
    [Fact]
    public void MissingOrNonInterruptibleCommandsAreIgnoredAndCallbackFailurePropagates()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var count = 0; events.Listen<JobInterrupted>(_ => count++); var worker = new Worker(services, new QueueManager(services), events, new Reporter());
        worker.NotifyJobOfSignal(15); worker.CurrentJob = new SignalJob(new object()); worker.NotifyJobOfSignal(15); Assert.Equal(0, count);
        var error = new InvalidOperationException("interrupt"); worker.CurrentJob = new SignalJob(new Interruptible { Error = error }); Assert.Same(error, Record.Exception(() => worker.NotifyJobOfSignal(15))); Assert.Equal(0, count);
    }
    [Fact]
    public async Task RunningDatabaseCommandReceivesSignalAndClearsReferencesBeforeCompletion()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var recorder = new SignalRecorder();
        using var root = new ServiceCollection().AddSingleton(recorder).AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<WaitingCommand>("waiting")).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); queue.PushCommand(new WaitingCommand()); var worker = provider.GetRequiredService<Worker>(); var order = new List<string>();
        provider.GetRequiredService<EventDispatcher>().Listen<JobInterrupted>(_ => order.Add("interrupted")); provider.GetRequiredService<EventDispatcher>().Listen<JobProcessed>(_ => order.Add("processed"));
        var running = worker.RunNextJobAsync("database", "default").AsTask();
        try
        {
            var command = await recorder.Started.Task.WaitAsync(TimeSpan.FromSeconds(10)); Assert.Same(command, worker.CurrentJob!.GetRunningCommand()); worker.NotifyJobOfSignal(15);
            var job = Assert.IsType<DatabaseJob>(await running.WaitAsync(TimeSpan.FromSeconds(10))); Assert.Equal(15, recorder.Signal); Assert.True(job.IsDeleted); Assert.Same(command, job.ResolvedJob); Assert.Null(job.GetRunningCommand()); Assert.Null(worker.CurrentJob); Assert.Equal(new[] { "interrupted", "processed" }, order);
            worker.NotifyJobOfSignal(15); Assert.Equal(2, order.Count);
        }
        finally { recorder.Finish.TrySetResult(); await running.WaitAsync(TimeSpan.FromSeconds(10)); }
    }
    [Fact]
    public async Task ThrowingHandlerAndReporterStillClearRunningJobAndCommand()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var reporter = new Reporter { ThrowOnReport = true };
        using var root = new ServiceCollection().AddSingleton<IQueueExceptionReporter>(reporter).AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<ThrowingCommand>("throwing")).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); queue.PushCommand(new ThrowingCommand()); var worker = provider.GetRequiredService<Worker>(); QueueJob? attempted = null;
        provider.GetRequiredService<EventDispatcher>().Listen<JobAttempted>(value => attempted = value.Job);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await worker.RunNextJobAsync("database", "default")); Assert.Null(worker.CurrentJob); Assert.NotNull(attempted); Assert.Null(attempted.GetRunningCommand());
    }
    private sealed class Interruptible : IInterruptible { public int? Signal; public Exception? Error; public void Interrupted(int signal) { if (Error is { } error) throw error; Signal = signal; } }
    [Fact]
    public async Task DaemonCancellationNotifiesActiveCommandBeforeGracefulStop()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var recorder = new SignalRecorder();
        using var root = new ServiceCollection().AddSingleton(recorder).AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<WaitingCommand>("waiting")).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); queue.PushCommand(new WaitingCommand()); var worker = provider.GetRequiredService<Worker>(); var order = new List<string>(); var events = provider.GetRequiredService<EventDispatcher>();
        events.Listen<WorkerInterrupted>(value => { Assert.Equal(15, value.Signal); order.Add("worker"); }); events.Listen<JobInterrupted>(_ => order.Add("job")); events.Listen<JobProcessed>(_ => order.Add("processed")); events.Listen<WorkerStopping>(_ => order.Add("stopped"));
        using var cancellation = new CancellationTokenSource(); var daemon = worker.DaemonAsync("database", "default", new WorkerOptions { Memory = 0, Sleep = 30 }, cancellation.Token).AsTask();
        try { await recorder.Started.Task.WaitAsync(TimeSpan.FromSeconds(10)); cancellation.Cancel(); Assert.Equal(0, await daemon.WaitAsync(TimeSpan.FromSeconds(10))); Assert.Equal(WorkerStopReason.Interrupted, worker.LastStopReason); Assert.Equal(new[] { "worker", "job", "processed", "stopped" }, order); Assert.Equal(0, queue.TotalSize()); Assert.Null(worker.CurrentJob); }
        finally { cancellation.Cancel(); recorder.Finish.TrySetResult(); await daemon.WaitAsync(TimeSpan.FromSeconds(10)); }
    }
    private sealed class SignalJob(object command) : QueueJob { public int GetterCalls; public override string? ConnectionName => "default"; public override object? GetRunningCommand() { GetterCalls++; return command; } }
    private sealed class Reporter : IQueueExceptionReporter { public bool ThrowOnReport; public void Report(Exception error) { if (ThrowOnReport) throw new InvalidOperationException("reporter"); } }
    public sealed class SignalRecorder
    {
        public TaskCompletionSource<WaitingCommand> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Finish { get; } = new(); public int? Signal;
    }
    public sealed class WaitingCommand : IShouldQueue, IInterruptible
    {
        private SignalRecorder? recorder;
        public async Task Handle(SignalRecorder value) { recorder = value; value.Started.TrySetResult(this); await value.Finish.Task.ConfigureAwait(false); }
        public void Interrupted(int signal) { recorder!.Signal = signal; recorder.Finish.TrySetResult(); }
    }
    public sealed class ThrowingCommand : IShouldQueue { public void Handle() => throw new InvalidOperationException("handler"); }
}
