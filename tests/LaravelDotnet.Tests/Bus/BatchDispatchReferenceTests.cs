using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Bus.Events;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public sealed class BatchDispatchReferenceTests
{
    private static readonly AsyncLocal<List<object?>?> Trace = new();
    private static readonly AsyncLocal<List<string>?> Handled = new();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "batch-dispatch.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void BatchAccountingAndChainsMatchLaravel(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; using var harness = new Harness(); Trace.Value = [];
        var pending = new PendingBatch(harness.Services, []);
        if (source == "chain-edits")
        {
            var head = new Command(); var first = new Command { Label = "first" }; var own = row.GetProperty("ownQueue").GetString(); first.OnQueue(own).OnConnection(own);
            var last = new Command { Label = "last" }; var front = new Command { Label = "front" };
            head.Chain([first]).PrependToChain(front).AppendToChain(last); first.Label = "mutated"; head.ChainQueue = "fallback"; head.ChainConnection = "fallback-connection"; head.ChainCatchCallbacks = [Callback("catch")];
            head.DispatchNextJobInChain(harness.Services); var frontCopy = Assert.IsType<Command>(Assert.Single(harness.Queue.Commands)); harness.Queue.Commands.Clear();
            frontCopy.DispatchNextJobInChain(harness.Services); var next = Assert.IsType<Command>(Assert.Single(harness.Queue.Commands));
            Assert.Equal(row.GetProperty("frontLabel").GetString(), frontCopy.Label); Assert.Equal(row.GetProperty("nextLabel").GetString(), next.Label); Assert.Equal(row.GetProperty("nextQueue").GetString(), next.Queue); Assert.Equal(row.GetProperty("nextConnection").GetString(), next.Connection);
            Assert.Equal(row.GetProperty("remaining").GetInt32(), next.Chained.Length); Assert.Equal(row.GetProperty("catchCount").GetInt32(), next.ChainCatchCallbacks.Length); Assert.Equal(row.GetProperty("headRemaining").GetInt32(), head.Chained.Length); Assert.Equal(row.GetProperty("chainQueue").GetString(), next.ChainQueue); Assert.Equal(row.GetProperty("chainConnection").GetString(), next.ChainConnection); return;
        }
        if (source == "chain-routing")
        {
            pending.OnConnection("batch-connection"); if (row.GetProperty("queue").GetString() is { } queueName) pending.OnQueue(queueName);
            var head = new Command(); head.OnQueue("custom-queue"); var tail = new Command();
            var batch = harness.Repository.Store(options: pending.Options).Add(new object[] { new object[] { head, tail } });
            AssertJson(row.GetProperty("state"), State(batch)); Assert.Equal(row.GetProperty("headQueue").GetString(), head.Queue); Assert.Equal(row.GetProperty("headChainQueue").GetString(), head.ChainQueue); Assert.Equal(row.GetProperty("headConnection").GetString(), head.Connection);
            Assert.Equal(row.GetProperty("chainCount").GetInt32(), head.Chained.Length); Assert.Equal(row.GetProperty("tailBatchMatches").GetBoolean(), ((IBatchable)head.Chained[0].Restore()).BatchId == batch.Id); Assert.Equal(row.GetProperty("headBatchMatches").GetBoolean(), head.BatchId == batch.Id); Assert.Single(harness.Queue.Commands); return;
        }
        pending.Progress(Callback("progress")).Then(Callback("then")).Catch(Callback("catch")).Finally(Callback("finally")).AllowFailures(row.GetProperty("allow").GetBoolean() ? new Delegate[] { Callback("failure") } : false);
        var current = harness.Repository.Store(options: pending.Options).Add(new object[] { new Command(), new Command() });
        var observed = new List<object> { new { state = State(current), trace = Trace.Value.ToArray(), events = harness.Events.ToArray() } };
        var index = 0; foreach (var operation in row.GetProperty("sequence").EnumerateArray())
        {
            if (operation.GetString() == "success") current.RecordSuccessfulJob("job"); else current.RecordFailedJob("job", new InvalidOperationException("failure-" + index));
            observed.Add(new { state = State(current.Fresh()!), trace = Trace.Value.ToArray(), events = harness.Events.ToArray() }); index++;
        }
        AssertJson(row.GetProperty("steps"), observed); Assert.Equal(2, harness.Queue.Commands.Count);
    }
    [Fact]
    public void DispatchAndAfterResponseUseStoredStateAndDeleteOnBulkFailure()
    {
        using var harness = new Harness(); var before = new BeforeObserver(); var pending = new PendingBatch(harness.Services, [new Command()]).WithName("imports").OnQueue("work").Before((Action<Batch>)before.Observe);
        var batch = pending.DispatchAfterResponse(); Assert.Equal(1, before.Calls); Assert.Empty(harness.Queue.Commands); Assert.Equal(0, batch.TotalJobs);
        harness.Services.GetRequiredService<BatchTermination>().Terminate(); Assert.Single(harness.Queue.Commands); Assert.Equal(1, batch.Fresh()!.TotalJobs); Assert.Equal("work", harness.Queue.LastQueue);
        Assert.Equal(batch.Id, ((IBatchable)harness.Queue.Commands[0]).BatchId);
        harness.Queue.Throw = true;
        var failure = Assert.Throws<InvalidOperationException>(() => new PendingBatch(harness.Services, [new Command()]).Dispatch()); Assert.Equal("bulk failed", failure.Message); Assert.Single(harness.Repository.Get());
    }
    [Fact]
    public void ConditionsAreLazyAndAddingJobsValidatesEveryYield()
    {
        using var harness = new Harness(); var pending = new PendingBatch(harness.Services, [new Command(), null, Array.Empty<object>(), 0, "", false]); Assert.Single(pending.Jobs);
        var evaluations = 0; Assert.Null(pending.DispatchIf((Func<bool>)(() => { evaluations++; return false; }))); Assert.Null(pending.DispatchUnless((Func<bool>)(() => { evaluations++; return true; }))); Assert.Equal(2, evaluations); Assert.Empty(harness.Repository.Get());
        IEnumerable<object> Generate() { yield return new Command(); yield return new Command(); }
        Assert.Same(pending, pending.Add(Generate())); Assert.Equal(3, pending.Jobs.Count);
        Assert.Throws<InvalidOperationException>(() => pending.Add(new object())); Assert.Equal(3, pending.Jobs.Count);
    }
    [Fact]
    public void SyncQueueAccountsForSuccessAndRunsChainsAndDelegateJobs()
    {
        using var harness = new Harness(sync: true); Handled.Value = []; Trace.Value = [];
        var head = new Command { Label = "head" }; var tail = new Command { Label = "tail" };
        var pending = new PendingBatch(harness.Services, [new object[] { head, tail }, (Action)(() => Handled.Value!.Add("closure"))]).Then(Callback("then")).Finally(Callback("finally"));
        var batch = pending.Dispatch(); Assert.Equal(new[] { "head", "tail", "closure" }, Handled.Value); Assert.Equal(3, batch.TotalJobs); Assert.Equal(0, batch.PendingJobs); Assert.True(batch.Finished());
        Assert.Equal(2, Trace.Value.Count); Assert.Single(harness.Events, value => (string)((object?[])value!)[0]! == "BatchStarted"); Assert.Single(harness.Events, value => (string)((object?[])value!)[0]! == "BatchFinished");
    }
    [Fact]
    public void SyncQueueRecordsFailureAndInvokesCatchWithoutChargingReleasedJobs()
    {
        using var harness = new Harness(sync: true); Trace.Value = []; var batch = harness.Repository.Store(options: new Dictionary<string, object?> { ["catch"] = new Delegate[] { Callback("catch") } }); harness.Repository.IncrementTotalJobs(batch.Id, 2);
        var released = new Command { BatchId = batch.Id, Mode = "release" }; harness.Services.GetRequiredService<SyncQueue>().Push(released); Assert.Equal(2, batch.Fresh()!.PendingJobs);
        var failed = new Command { BatchId = batch.Id, Mode = "throw" }; Assert.Throws<InvalidOperationException>(() => harness.Services.GetRequiredService<SyncQueue>().Push(failed));
        Assert.Equal(1, batch.Fresh()!.FailedJobs); Assert.True(batch.Fresh()!.Cancelled()); Assert.Single(Trace.Value);
    }
    [Fact]
    public void NestedBatchInAChainResumesTheRemainderAfterItsJobsFinish()
    {
        using var harness = new Harness(sync: true); Handled.Value = []; Trace.Value = [];
        var nested = new PendingBatch(harness.Services, [new Command { Label = "inner-1" }, new Command { Label = "inner-2" }]);
        var batch = new PendingBatch(harness.Services, [new object[] { nested, new Command { Label = "after" } }]).Dispatch();
        Assert.Equal(new[] { "inner-1", "inner-2", "after" }, Handled.Value); Assert.Equal(0, batch.PendingJobs); Assert.True(batch.Finished()); Assert.Equal(2, harness.Repository.Get().Count);
    }
    [Fact]
    public void CallbackFailuresAreReportedAndDoNotPreventLaterCallbacks()
    {
        using var harness = new Harness(); Trace.Value = [];
        var pending = new PendingBatch(harness.Services, []).Before((Action)(() => throw new InvalidOperationException("before"))).Before(Callback("before"));
        var batch = pending.Dispatch(); Assert.Single(Trace.Value); Assert.Equal("before", Assert.Single(harness.Reports.Errors).Message); Assert.Equal(0, batch.TotalJobs);
        var callbackBatch = harness.Repository.Store(options: new Dictionary<string, object?> { ["progress"] = new Delegate[] { (Action)(() => throw new InvalidOperationException("progress")), Callback("progress") } });
        harness.Repository.IncrementTotalJobs(callbackBatch.Id, 1); callbackBatch = callbackBatch.Fresh()!; callbackBatch.RecordSuccessfulJob("job"); Assert.Equal(2, harness.Reports.Errors.Count); Assert.Equal(2, Trace.Value.Count);
    }
    [Fact]
    public void ManagedOptionTokensAreExplicitlyProcessLocalAndFailureIsClearAfterDisposal()
    {
        var serializer = new ManagedBatchOptionsSerializer(); var token = serializer.Serialize(new Dictionary<string, object?> { ["callback"] = (Action)(() => { }) });
        Assert.IsType<Action>(serializer.Deserialize(token)["callback"]); serializer.Dispose(); Assert.Throws<InvalidDataException>(() => serializer.Deserialize(token));
    }
    [Fact]
    public void AsyncCallbacksCompleteWithoutCapturingTheCallersSynchronizationContext()
    {
        using var harness = new Harness(); Trace.Value = [];
        var pending = new PendingBatch(harness.Services, []).Before((Func<Batch, Task>)(static async batch => { await Task.Yield(); Trace.Value!.Add(State(batch)); }));
        var previous = SynchronizationContext.Current; var context = new RejectingContext();
        try { SynchronizationContext.SetSynchronizationContext(context); pending.Dispatch(); Assert.Same(context, SynchronizationContext.Current); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Assert.Single(Trace.Value);
    }
    private sealed class RejectingContext : SynchronizationContext { public override void Post(SendOrPostCallback d, object? state) => throw new InvalidOperationException("A callback captured the caller context."); }
    private sealed class BeforeObserver { public int Calls; public void Observe(Batch batch) { Calls++; Assert.Equal(0, batch.TotalJobs); } }
    [Fact]
    public void QueuedDelegatesResolveDependenciesAndReceiveTheirQueueContext()
    {
        using var harness = new Harness(sync: true); Trace.Value = [];
        var command = new CallQueuedClosure((Func<CallQueuedClosure, IServiceProvider, Task>)(static async (job, services) =>
        {
            await Task.Yield(); Assert.NotNull(job.Job); Assert.NotNull(job.Job.Uuid); Assert.NotNull(services.GetRequiredService<IBatchRepository>()); Trace.Value!.Add(job.Name);
        })).WithName("context");
        Assert.True(command.DeleteWhenMissingModels); Assert.StartsWith("context - Closure (", command.DisplayName());
        harness.Services.GetRequiredService<SyncQueue>().Push(command); Assert.Equal("context", Assert.Single(Trace.Value));
    }
    private static Action<Batch, Exception?> Callback(string kind) => (batch, error) => Trace.Value!.Add(new object?[] { kind, State(batch), error?.Message });
    private static object State(Batch batch) => new { total = batch.TotalJobs, pending = batch.PendingJobs, failed = batch.FailedJobs, failedIds = batch.FailedJobIds, finished = batch.Finished(), cancelled = batch.Cancelled() };
    private static void AssertJson(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + expected + "\nActual: " + JsonSerializer.Serialize(actual));
    private sealed class Command : Queueable, IShouldQueue, IBatchable, IInteractsWithQueue
    {
        public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } public QueueJob? Job { get; set; } public string Label { get; set; } = "job"; public string Mode { get; set; } = "handle";
        public void Handle() { Handled.Value?.Add(Label); if (Mode == "release") this.Release(5); if (Mode == "throw") throw new InvalidOperationException("handler"); }
    }
    private sealed class RecordingQueue : IQueue
    {
        public List<object> Commands { get; } = []; public string? LastQueue; public bool Throw;
        public object? Push(object command, string? queue = null) { Commands.Add(command); LastQueue = queue; return null; }
        public object? Later(object delay, object command, string? queue = null) => Push(command, queue);
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) { if (Throw) throw new InvalidOperationException("bulk failed"); foreach (var command in commands) Push(command, queue); }
    }
    private sealed class Reports : IQueueExceptionReporter { public List<Exception> Errors { get; } = []; public void Report(Exception error) => Errors.Add(error); }
    private sealed class Harness : IDisposable
    {
        private readonly SqliteConnection database = new("Data Source=:memory:"); private readonly ManagedBatchOptionsSerializer codec = new(); private readonly ServiceProvider root; private readonly IServiceScope scope;
        public RecordingQueue Queue { get; } = new(); public Reports Reports { get; } = new(); public List<object?> Events { get; } = []; public IServiceProvider Services => scope.ServiceProvider; public IBatchRepository Repository => Services.GetRequiredService<IBatchRepository>();
        public Harness(bool sync = false)
        {
            database.Open(); var registrations = new ServiceCollection().AddLaravelBatches().AddSingleton<IQueueExceptionReporter>(Reports);
            if (sync) registrations.AddLaravelSyncQueue(); else registrations.AddLaravelBus(options => options.QueueResolver = (_, _) => Queue);
            registrations.AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(database, serializer: codec, services: provider)); root = registrations.BuildServiceProvider(validateScopes: true); scope = root.CreateScope();
            ((SqliteBatchRepository)Repository).CreateRepository(); var dispatcher = Services.GetRequiredService<EventDispatcher>();
            dispatcher.Listen<BatchStarted>(message => { Events.Add(new object?[] { "BatchStarted", State(message.Batch), null }); }); dispatcher.Listen<BatchFinished>(message => { Events.Add(new object?[] { "BatchFinished", State(message.Batch), null }); }); dispatcher.Listen<BatchCanceled>(message => { Events.Add(new object?[] { "BatchCanceled", State(message.Batch), message.Exception?.Message }); });
        }
        public void Dispose() { scope.Dispose(); root.Dispose(); codec.Dispose(); database.Dispose(); }
    }
}
