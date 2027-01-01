using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class WorkerCallbackTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-worker.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (row.TryGetProperty("phase", out var phase) && phase.GetString() == "callbacks") yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task OriginalCallbackAssertionsReplay(string source, string expected)
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var stopping = new List<WorkerStopping>(); events.Listen<WorkerStopping>(value => stopping.Add(value)); var assertions = new List<object?[]>();
        void True(bool value) { Assert.True(value); assertions.Add(["true", true]); } void False(bool value) { Assert.False(value); assertions.Add(["false", false]); }
        var reporter = new Reporter();
        if (source == "testWorkerPicksJobUsingCustomCallbacks")
        {
            var connection = new Connection(); var normal = new Job(); var custom = new Job(); connection.Add("default", normal); connection.Add("custom", custom); var manager = Manager(services, connection); var worker = new TestWorker(services, manager, events, reporter);
            await worker.RunNextJobAsync("default", "default"); await worker.RunNextJobAsync("default", "default"); True(normal.Fired); False(custom.Fired);
            var other = new Connection(); var otherNormal = new Job(); var otherCustom = new Job(); other.Add("default", otherNormal); other.Add("custom", otherCustom); var named = new TestWorker(services, Manager(services, other), events, reporter).SetName("myworker");
            Worker.PopUsing("myworker", (pop, _) => ValueTask.FromResult(pop("custom")));
            try { await named.RunNextJobAsync("default", "default"); await named.RunNextJobAsync("default", "default"); False(otherNormal.Fired); True(otherCustom.Fired); }
            finally { Worker.PopUsing("myworker", null); }
        }
        else
        {
            var worker = new TestWorker(services, Manager(services, new Connection()), events, reporter); Worker.KillUsing(status => throw new RuntimeException($"Killed with status [{status}].")); Exception? caught = null;
            try { caught = Assert.Throws<RuntimeException>(() => worker.Kill(124, new WorkerOptions(), WorkerStopReason.TimedOut)); }
            finally { Worker.KillUsing(null); Assert.Single(stopping); assertions.Add(["same", stopping.Count]); True(stopping.Any(value => value.Status == 124 && value.Reason == WorkerStopReason.TimedOut)); }
            assertions.Add(["throws", caught!.GetType().Name]); assertions.Add(["message", caught.Message]);
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
    }
    [Fact]
    public async Task AsyncPopReceivesQueueListAndForwardsExplicitDriverIndex()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var connection = new Connection(); var custom = new Job(); connection.Add("custom", custom); var worker = new TestWorker(services, Manager(services, connection), events, new Reporter()).SetName("indexed"); var popped = 0;
        events.Listen<JobPopped>(_ => popped++); Worker.PopUsing("indexed", async (pop, queues) => { Assert.Equal("high,low", queues); await Task.Yield(); return pop("custom", 7); });
        try { await worker.RunNextJobAsync("default", "high,low"); Assert.True(custom.Fired); Assert.Equal(new[] { ("custom", 7) }, connection.Polls); Assert.Equal(1, popped); }
        finally { Worker.PopUsing("indexed", null); }
    }
    [Fact]
    public async Task CallbackErrorsAreReportedAndRemovalRestoresNormalPolling()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var connection = new Connection(); var queued = new Job(); connection.Add("default", queued); var reporter = new Reporter(); var worker = new TestWorker(services, Manager(services, connection), events, reporter); worker.SetName("failure"); worker.ReportJobExceptions = false; var error = new InvalidOperationException("pop");
        Worker.PopUsing("failure", async (_, _) => { await Task.Yield(); throw error; });
        try { Assert.Null(await worker.RunNextJobAsync("default", "default", new WorkerOptions { Sleep = 5 })); Assert.Same(error, Assert.Single(reporter.Errors)); Assert.Equal(new[] { 1d, 5d }, worker.Sleeps); Assert.False(queued.Fired); }
        finally { Worker.PopUsing("failure", null); }
        await worker.RunNextJobAsync("default", "default"); Assert.True(queued.Fired);
    }
    [Fact]
    public async Task CallbackChangesInChildExecutionContextDoNotMutateParentRegistration()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var connection = new Connection(); var parent = new Job(); var child = new Job(); connection.Add("parent", parent); connection.Add("child", child); var worker = new TestWorker(services, Manager(services, connection), events, new Reporter()).SetName("context");
        Worker.PopUsing("context", (pop, _) => ValueTask.FromResult(pop("parent")));
        try
        {
            await Task.Run(async () => { Worker.PopUsing("context", (pop, _) => ValueTask.FromResult(pop("child"))); await worker.RunNextJobAsync("default", "unused"); Assert.True(child.Fired); });
            await worker.RunNextJobAsync("default", "unused"); Assert.True(parent.Fired);
        }
        finally { Worker.PopUsing("context", null); }
    }
    [Fact]
    public async Task NamedHookCanSelectARealDatabaseQueueOutsideDefaultSelection()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var root = new ServiceCollection().AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("command")).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var manager = provider.GetRequiredService<QueueManager>(); var queue = (DatabaseQueue)manager.Connection(); queue.CreateRepository(); queue.PushCommand(new Command(), "custom"); manager.Pause("database", "custom"); var worker = provider.GetRequiredService<Worker>().SetName("database-custom");
        Worker.PopUsing("database-custom", (pop, _) => ValueTask.FromResult(pop("custom")));
        try { var job = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default")); Assert.Equal("custom", job.Queue); Assert.True(job.IsDeleted); Assert.Equal(0, queue.TotalSize()); }
        finally { Worker.PopUsing("database-custom", null); }
    }
    private static QueueManager Manager(IServiceProvider provider, Connection connection) => new(provider, new QueueManagerOptions().AddConnection("default", _ => connection));
    private sealed class RuntimeException(string message) : Exception(message);
    private sealed class Reporter : IQueueExceptionReporter { public List<Exception> Errors { get; } = []; public void Report(Exception error) => Errors.Add(error); }
    private sealed class TestWorker(IServiceProvider provider, QueueManager manager, EventDispatcher events, Reporter reporter) : Worker(provider, manager, events, reporter)
    {
        public List<double> Sleeps { get; } = []; public override ValueTask SleepAsync(double seconds, CancellationToken cancellationToken = default) { Sleeps.Add(seconds); return ValueTask.CompletedTask; }
        [DoesNotReturn] protected override void TerminateProcess(int status) => throw new InvalidOperationException("Unexpected process termination in the unit harness.");
    }
    private sealed class Job : QueueJob { public bool Fired; public override ValueTask FireAsync(IServiceProvider services) { Fired = true; return ValueTask.CompletedTask; } }
    private sealed class Connection : IQueue, IIndexedQueueConsumer, IQueueConnection
    {
        private readonly Dictionary<string, System.Collections.Generic.Queue<QueueJob>> jobs = new(); public List<(string Queue, int Index)> Polls { get; } = []; public string? ConnectionName { get; set; }
        public void Add(string queue, QueueJob job) { if (!jobs.TryGetValue(queue, out var values)) jobs[queue] = values = new(); values.Enqueue(job); }
        public QueueJob? Pop(string? queue = null) => Pop(queue ?? "default", 0);
        public QueueJob? Pop(string queue, int index) { Polls.Add((queue, index)); return jobs.TryGetValue(queue, out var values) && values.TryDequeue(out var job) ? job : null; }
        public object? Push(object command, string? queue = null) => throw new NotSupportedException(); public object? Later(object delay, object command, string? queue = null) => throw new NotSupportedException(); public void Bulk(IReadOnlyList<object> commands, string? queue = null) => throw new NotSupportedException();
    }
    public sealed class Command { public void Handle() { } }
}
