using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class WorkerLifecycleReferenceTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-worker.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (row.TryGetProperty("phase", out var phase) && phase.GetString() == "lifecycle") yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task OriginalLifecycleAssertionsReplay(string source, string expected)
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var recorded = new List<object>();
        events.Listen<JobProcessing>(value => recorded.Add(value)); events.Listen<JobProcessed>(value => recorded.Add(value)); events.Listen<WorkerStarting>(value => recorded.Add(value)); events.Listen<WorkerIdle>(value => recorded.Add(value)); events.Listen<WorkerStopping>(value => recorded.Add(value));
        var connection = new Connection(); var manager = new QueueManager(services, new QueueManagerOptions().AddConnection("default", _ => connection)); var reporter = new Reporter(); var clock = new Clock(); var flags = new System.Collections.Generic.Queue<bool>([false, true]);
        bool Maintenance() => flags.TryDequeue(out var down) ? down : throw new LoopBreaker();
        var worker = new Insomniac(services, manager, events, reporter, clock, source == "testJobRunsIfAppIsNotInMaintenanceMode" ? Maintenance : null); var options = new WorkerOptions(); var assertions = new List<object?[]>();
        void True(bool value) { Assert.True(value); assertions.Add(["true", true]); } void False(bool value) { Assert.False(value); assertions.Add(["false", false]); }
        void Same(object? value) => assertions.Add(["same", value]);
        void Count<T>() => Same(recorded.OfType<T>().Count());
        void Dispatched<T>(Func<T, bool> predicate) { Assert.Contains(recorded.OfType<T>(), value => predicate(value)); assertions.Add(["true", true]); }
        var first = new Job(); var second = new Job();
        switch (source)
        {
            case "testWorkerMemoryExceededWhenMemoryIsZero": False(new Worker(services, manager, events, reporter).MemoryExceeded(0)); break;
            case "testWorkerMemoryExceededWhenMemoryGreaterThanZero": True(new Worker(services, manager, events, reporter).MemoryExceeded(1)); break;
            case "testWorkerMemoryExceededWhenMemoryIsNegative": False(new Worker(services, manager, events, reporter).MemoryExceeded(-1)); break;
            case "testWorkerMemoryExceededWhenMemoryIsAPercentage": var memory = new MemoryWorker(services, manager, events, reporter); True(memory.MemoryExceeded("50%")); False(memory.MemoryExceeded("51%")); break;
            case "testWorkerStopsWhenQueueIsEmptyForConfiguredSeconds": options.StopWhenEmptyFor = 5; Same(await worker.DaemonAsync("default", "queue", options)); Count<WorkerIdle>(); Dispatched<WorkerStopping>(value => value.Status == 0 && ReferenceEquals(value.WorkerOptions, options) && value.Reason == WorkerStopReason.QueueEmptyFor); break;
            case "testWorkerResetsQueueEmptyTimerAfterProcessingJob":
                options.StopWhenEmptyFor = 5; var reset = new Job(_ => clock.Now = DateTimeOffset.FromUnixTimeSeconds(10)); connection.Add(reset); var status = await worker.DaemonAsync("default", "queue", options); True(reset.Fired); Same(status); Same(clock.Now.ToUnixTimeSeconds()); Count<WorkerIdle>(); Dispatched<WorkerStopping>(value => value.Reason == WorkerStopReason.QueueEmptyFor); break;
            case "testJobRunsIfAppIsNotInMaintenanceMode":
                var maintained = new Job(value => value.AttemptsRun++); var notRun = new Job(value => value.AttemptsRun++); connection.Add(maintained, notRun); await Assert.ThrowsAsync<LoopBreaker>(async () => await worker.DaemonAsync("default", "queue", options)); Same(maintained.AttemptsRun); Same(notRun.AttemptsRun); break;
            case "testWorkerStopsWhenMemoryExceeded":
                connection.Add(first, second); worker.StopOnMemoryExceeded = true; var stopped = await worker.DaemonAsync("default", "queue", options); True(first.Fired); False(second.Fired); Same(stopped); Count<JobProcessing>(); Count<JobProcessed>(); break;
            case "testWorkerCanWorkUntilQueueIsEmpty":
                options.StopWhenEmpty = true; connection.Add(first, second); var empty = await worker.DaemonAsync("default", "queue", options); True(second.Fired); Same(empty); Count<JobProcessing>(); Count<JobProcessed>(); break;
            case "testWorkerStartingIsDispatched": options.StopWhenEmpty = true; connection.Add(first, second); await worker.DaemonAsync("default", "queue", options); True(first.Fired); True(second.Fired); Count<WorkerStarting>(); break;
            case "testWorkerIdleIsDispatched": options.StopWhenEmpty = true; await worker.DaemonAsync("default", "queue", options); Count<WorkerIdle>(); Dispatched<WorkerIdle>(value => value.ConnectionName == "default" && value.Queue == "queue" && ReferenceEquals(value.WorkerOptions, options)); break;
            case "testWorkerStoppingIsDispatched":
                options.StopWhenEmpty = true; connection.Add(first, second); await worker.DaemonAsync("default", "queue", options); True(first.Fired); True(second.Fired);
                Dispatched<WorkerStopping>(value => value.Status == 0 && ReferenceEquals(value.WorkerOptions, options) && value.Reason == WorkerStopReason.QueueEmpty && value.JobsProcessed == 2 && value.LastJobProcessedAt is not null && value.MemoryUsage > 0 && value.ConnectionName == "default" && value.Queue == "queue"); break;
            case "testWorkerStopsWithLostConnectionReason": case "testWorkerDoesNotStopOnLostConnectionWhenDisabled":
                options.StopWhenEmpty = true; worker.StopOnLostConnection = source == "testWorkerStopsWithLostConnectionReason"; var lost = new Job(_ => throw new Exception("server has gone away")); connection.Add(lost); await worker.DaemonAsync("default", "queue", options); True(lost.Fired);
                Dispatched<WorkerStopping>(value => value.Status == 0 && ReferenceEquals(value.WorkerOptions, options) && value.Reason == (worker.StopOnLostConnection ? WorkerStopReason.LostConnection : WorkerStopReason.QueueEmpty)); break;
            default: throw new InvalidOperationException(source);
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.UnixEpoch; public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Reporter : IQueueExceptionReporter { public void Report(Exception error) { } }
    private sealed class LoopBreaker : Exception { }
    private sealed class Insomniac(IServiceProvider services, QueueManager manager, EventDispatcher events, IQueueExceptionReporter reporter, Clock clock, Func<bool>? maintenance) : Worker(services, manager, events, reporter, clock, maintenance)
    { public bool StopOnMemoryExceeded; public override bool MemoryExceeded(object? memoryLimit) => StopOnMemoryExceeded; public override ValueTask SleepAsync(double seconds, CancellationToken cancellationToken = default) { clock.Now = clock.Now.AddSeconds(seconds); return ValueTask.CompletedTask; } }
    private sealed class MemoryWorker(IServiceProvider services, QueueManager manager, EventDispatcher events, IQueueExceptionReporter reporter) : Worker(services, manager, events, reporter)
    { protected override double CurrentMemoryUsage() => 512; protected override double AvailableMemoryLimit() => 1024; }
    private sealed class Job(Action<Job>? callback = null) : QueueJob
    {
        public bool Fired; public int AttemptsRun; public override int Attempts => AttemptsRun;
        public override ValueTask FireAsync(IServiceProvider services) { Fired = true; callback?.Invoke(this); return ValueTask.CompletedTask; }
        public override void Fail(Exception? error = null) { MarkAsFailed(); Delete(); }
    }
    private sealed class Connection : IQueue, IQueueConsumer, IQueueConnection
    {
        private readonly System.Collections.Generic.Queue<QueueJob> jobs = new(); public string? ConnectionName { get; set; }
        public void Add(params QueueJob[] values) { foreach (var job in values) jobs.Enqueue(job); }
        public QueueJob? Pop(string? queue = null) => jobs.TryDequeue(out var job) ? job : null;
        public object? Push(object command, string? queue = null) => throw new NotSupportedException(); public object? Later(object delay, object command, string? queue = null) => throw new NotSupportedException(); public void Bulk(IReadOnlyList<object> commands, string? queue = null) => throw new NotSupportedException();
    }
}
