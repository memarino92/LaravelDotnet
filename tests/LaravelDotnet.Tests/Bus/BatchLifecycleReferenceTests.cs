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

public sealed class BatchLifecycleReferenceTests
{
    private static readonly AsyncLocal<Callbacks?> Current = new();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "batch-lifecycle.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalBatchLifecycleMethodsMatchLaravel(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var expected = document.RootElement; Current.Value = new(); using var harness = new Harness();
        var assertions = new List<object?>(); var callbacks = Current.Value;
        void Record(string kind, object? value) => assertions.Add(new object?[] { kind, Normalize(value) });
        void Same(object? left, object? right) { Assert.Equal(left, right); Record("same", right); }
        void Equal(long left, long right) { Assert.Equal(left, right); Record("equals", right); }
        void IsString(object? value) { Assert.IsType<string>(value); Record("string", true); }
        void IsBatch(Batch? value) { Assert.IsType<Batch>(value); Record("instance", "Batch"); }
        void IsDate(object value) { Assert.IsType<DateTimeOffset>(value); Record("instance", "CarbonImmutable"); }
        Batch Create(bool allowFailures = false) => harness.Repository.Store(options: new PendingBatch(harness.Services, [])
            .Progress((Action<Batch>)Progress).Then((Action<Batch>)Then).Catch((Action<Batch, Exception?>)Catch).Finally((Action<Batch>)Finally)
            .AllowFailures(allowFailures).OnConnection("test-connection").OnQueue("test-queue").Options);
        switch (source)
        {
            case "test_jobs_can_be_added_to_the_batch":
            {
                var batch = Create(); var first = new Command(); var second = new Command(); batch = batch.Add(new object[] { first, second, (Action)(() => { }) });
                Equal(3, batch.TotalJobs); Equal(3, batch.PendingJobs); IsString(first.BatchId); IsDate(batch.CreatedAt); break;
            }
            case "test_jobs_can_be_added_to_pending_batch":
            {
                var pending = new PendingBatch(harness.Services, []); Same(0, pending.Jobs.Count); pending.Add(new object[] { new Command() }); Same(1, pending.Jobs.Count); pending.Add(new Command()); Same(2, pending.Jobs.Count); break;
            }
            case "test_jobs_can_be_added_to_the_pending_batch_from_iterable":
            {
                var pending = new PendingBatch(harness.Services, []); Same(0, pending.Jobs.Count); IEnumerable<object> Jobs() { for (var index = 0; index < 3; index++) yield return new Command(); }
                pending.Add(Jobs()); Same(3, pending.Jobs.Count); break;
            }
            case "test_processed_jobs_can_be_calculated":
            {
                var batch = Create(); batch.TotalJobs = 10; batch.PendingJobs = 4; Equal(6, batch.ProcessedJobs()); Equal(60, batch.Progress()); break;
            }
            case "test_successful_jobs_can_be_recorded":
            {
                var batch = Create().Add(new object[] { new Command(), new Command() }); Equal(2, batch.PendingJobs); batch.RecordSuccessfulJob("test-id"); batch.RecordSuccessfulJob("test-id");
                IsBatch(callbacks.FinallyBatch); IsBatch(callbacks.ProgressBatch); IsBatch(callbacks.ThenBatch); batch = batch.Fresh()!;
                Equal(0, batch.PendingJobs); Same(true, batch.Finished()); Equal(1, callbacks.Finally); Equal(2, callbacks.Progress); Equal(1, callbacks.Then); break;
            }
            case "test_batch_finished_event_is_dispatched":
            {
                var batch = Create().Add(new object[] { new Command() }); batch.RecordSuccessfulJob("test-id"); Same(1, harness.Started.Count); Same(true, ReferenceEquals(batch, harness.Started[0].Batch));
                Same(1, harness.Finished.Count); var finished = harness.Finished[0].Batch; Same(true, finished.Id == batch.Id && finished.Finished() && finished.PendingJobs == 0); break;
            }
            case "test_batch_started_event_is_dispatched":
            {
                var batch = Create().Add(new object[] { new Command(), new Command() }); batch.RecordSuccessfulJob("test-id-1"); batch.RecordSuccessfulJob("test-id-2");
                Same(1, harness.Started.Count); Same(true, ReferenceEquals(batch, harness.Started[0].Batch)); Same(1, harness.Finished.Count); break;
            }
            case "test_batch_started_event_is_dispatched_when_first_job_fails":
            {
                var batch = Create(true).Add(new object[] { new Command(), new Command() }); batch.RecordFailedJob("test-id-1", new InvalidOperationException("Something went wrong.")); batch.RecordFailedJob("test-id-2", new InvalidOperationException("Something else went wrong."));
                Same(1, harness.Started.Count); Same(true, ReferenceEquals(batch, harness.Started[0].Batch)); break;
            }
            case "test_failed_jobs_can_be_recorded_while_not_allowing_failures":
            case "test_failed_jobs_can_be_recorded_while_allowing_failures":
            {
                var allow = source == "test_failed_jobs_can_be_recorded_while_allowing_failures"; var batch = Create(allow).Add(new object[] { new Command(), new Command() }); Equal(2, batch.PendingJobs);
                batch.RecordFailedJob("test-id", new InvalidOperationException("Something went wrong.")); batch.RecordFailedJob("test-id", new InvalidOperationException("Something else went wrong."));
                if (!allow) IsBatch(callbacks.FinallyBatch); Same(false, callbacks.ThenBatch is not null); batch = batch.Fresh()!;
                Equal(2, batch.PendingJobs); Equal(2, batch.FailedJobs); Same(!allow, batch.Finished()); Same(!allow, batch.Cancelled());
                if (allow) { Equal(1, callbacks.Catch); Equal(2, callbacks.Progress); }
                else { Equal(1, callbacks.Finally); Equal(0, callbacks.Progress); Equal(1, callbacks.Catch); }
                Same("Something went wrong.", callbacks.CatchError!.Message); break;
            }
            case "test_pending_batch_filters_out_falsy_jobs":
            {
                var first = new Command(); var second = new Command(); var pending = new PendingBatch(harness.Services, [first, null, second, Array.Empty<object>(), 0, "", false]);
                Same(2, pending.Jobs.Count); Same(true, pending.Jobs.Contains(first)); Same(true, pending.Jobs.Contains(second)); break;
            }
            case "test_failure_callbacks_execute_correctly":
            {
                var pending = new PendingBatch(harness.Services, []).AllowFailures(new Delegate[] { (Func<Batch, Exception?, bool>)FailureOne, (Action<Batch, Exception?>)FailureTwo, (Action<Batch, Exception?>)FailureThree }).OnConnection("test-connection").OnQueue("test-queue");
                var batch = harness.Repository.Store(options: pending.Options).Add(new object[] { new Command() }); batch.RecordFailedJob("test-id", new InvalidOperationException("Comprehensive callback test."));
                Same(true, callbacks.FailureOne); Same(true, callbacks.FailureTwo); IsBatch(callbacks.FailureBatch); Same("Comprehensive callback test.", callbacks.FailureError!.Message); Same(batch.Id, callbacks.FailureBatch!.Id);
                Same("Batch", callbacks.FailureBatch.GetType().Name); Same("RuntimeException", callbacks.FailureError is InvalidOperationException ? "RuntimeException" : callbacks.FailureError.GetType().Name); Equal(2, callbacks.FailureArguments!.Length); break;
            }
            case "test_batch_can_be_cancelled": { var batch = Create(); batch.Cancel(); Same(true, batch.Fresh()!.Cancelled()); break; }
            case "test_batch_cancelled_event_is_dispatched":
            {
                var batch = Create(); var error = new InvalidOperationException("Something went wrong."); batch.Cancel(error); Same(1, harness.Canceled.Count);
                var canceled = harness.Canceled[0]; Same(true, canceled.Batch.Id == batch.Id && canceled.Batch.Cancelled() && ReferenceEquals(error, canceled.Exception)); break;
            }
            case "test_batch_can_be_deleted": { var batch = Create(); batch.Delete(); Same(null, batch.Fresh()); break; }
            case "test_batch_state_can_be_inspected":
            {
                var batch = Create(); Same(false, batch.Finished()); batch.FinishedAt = DateTimeOffset.UtcNow; Same(true, batch.Finished());
                batch.Options["progress"] = Array.Empty<object>(); Same(false, batch.HasProgressCallbacks()); batch.Options["progress"] = new object[] { 1 }; Same(true, batch.HasProgressCallbacks());
                batch.Options["then"] = Array.Empty<object>(); Same(false, batch.HasThenCallbacks()); batch.Options["then"] = new object[] { 1 }; Same(true, batch.HasThenCallbacks());
                Same(false, batch.AllowsFailures()); batch.Options["allowFailures"] = true; Same(true, batch.AllowsFailures()); Same(false, batch.HasFailures()); batch.FailedJobs = 1; Same(true, batch.HasFailures());
                batch.Options["catch"] = Array.Empty<object>(); Same(false, batch.HasCatchCallbacks()); batch.Options["catch"] = new object[] { 1 }; Same(true, batch.HasCatchCallbacks());
                Same(false, batch.Cancelled()); batch.CancelledAt = DateTimeOffset.UtcNow; Same(true, batch.Cancelled()); IsString(JsonSerializer.Serialize(batch)); break;
            }
            case "test_chain_can_be_added_to_batch":
            {
                var batch = Create(); var first = new ChainHeadJob(); var second = new SecondTestJob(); var third = new ThirdTestJob(); batch = batch.Add(new object[] { new object[] { first, second, third } });
                VerifySnapshot(second, first.Chained[0]); VerifySnapshot(third, first.Chained[1]); Equal(3, batch.TotalJobs); Equal(3, batch.PendingJobs); Same("test-queue", first.ChainQueue); IsString(first.BatchId); IsString(second.BatchId); IsString(third.BatchId); IsDate(batch.CreatedAt); break;
            }
            case "test_chained_jobs_in_batch_preserve_their_queue_when_batch_has_no_queue":
            {
                var pending = new PendingBatch(harness.Services, []).OnConnection("test-connection"); var batch = harness.Repository.Store(options: pending.Options); var first = new ChainHeadJob(); first.OnQueue("custom-queue"); var second = new SecondTestJob(); second.OnQueue("custom-queue");
                batch.Add(new object[] { new object[] { first, second } }); VerifySnapshot(second, first.Chained[0]); Same("custom-queue", second.Queue); Same("custom-queue", first.Queue); break;
            }
            default: throw new InvalidOperationException("Unhandled original lifecycle method.");
        }
        AssertJson(expected.GetProperty("assertions"), assertions); AssertJson(expected.GetProperty("bulk"), harness.Queue.BulkCalls);
        AssertJson(expected.GetProperty("rows"), harness.Repository.Get().Select(State).ToArray());
        AssertJson(expected.GetProperty("callbacks"), new Dictionary<string, int> { ["progress"] = callbacks.Progress, ["then"] = callbacks.Then, ["catch"] = callbacks.Catch, ["finally"] = callbacks.Finally });
    }
    private static object? Normalize(object? value) => value is string text && Guid.TryParse(text, out _) ? "<batch-id>" : value;
    private static object State(Batch batch) => new { total = batch.TotalJobs, pending = batch.PendingJobs, failed = batch.FailedJobs, failedIds = batch.FailedJobIds, finished = batch.Finished(), cancelled = batch.Cancelled() };
    private static void VerifySnapshot(object original, IQueueCommandSnapshot snapshot) { Assert.Equal(original.GetType(), snapshot.Restore().GetType()); Assert.Equal(new QueueCommandSerializer().Capture(original).Body, snapshot.Body); }
    private static void AssertJson(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + expected + "\nActual: " + JsonSerializer.Serialize(actual));
    private static void Progress(Batch batch) { Current.Value!.Progress++; Current.Value.ProgressBatch = batch; }
    private static void Then(Batch batch) { Current.Value!.Then++; Current.Value.ThenBatch = batch; }
    private static void Catch(Batch batch, Exception? error) { Current.Value!.Catch++; Current.Value.CatchError = error; }
    private static void Finally(Batch batch) { Current.Value!.Finally++; Current.Value.FinallyBatch = batch; }
    private static bool FailureOne(Batch batch, Exception? error) => Current.Value!.FailureOne = true;
    private static void FailureTwo(Batch batch, Exception? error) => Current.Value!.FailureTwo = true;
    private static void FailureThree(Batch batch, Exception? error) { Current.Value!.FailureBatch = batch; Current.Value.FailureError = error; Current.Value.FailureArguments = [batch, error]; }
    private sealed class Callbacks { public int Progress, Then, Catch, Finally; public Batch? ProgressBatch, ThenBatch, FinallyBatch, FailureBatch; public Exception? CatchError, FailureError; public bool FailureOne, FailureTwo; public object?[]? FailureArguments; }
    private class Command : Queueable, IBatchable { public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } }
    private sealed class ChainHeadJob : Command { }
    private sealed class SecondTestJob : Command { }
    private sealed class ThirdTestJob : Command { }
    private sealed class RecordingQueue : IQueue
    {
        public List<object> BulkCalls { get; } = [];
        public object? Push(object command, string? queue = null) => throw new NotSupportedException(); public object? Later(object delay, object command, string? queue = null) => throw new NotSupportedException();
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) => BulkCalls.Add(new { queue, data = "", jobs = commands.Select(Job).ToArray() });
        private static object Job(object command)
        {
            var options = command as Queueable; var name = command.GetType().Name; var kind = command is CallQueuedClosure ? "closure" : name is nameof(ChainHeadJob) or nameof(SecondTestJob) or nameof(ThirdTestJob) ? name : "job";
            return new { kind, batch = command is IBatchable { BatchId: not null }, queue = options?.Queue, connection = options?.Connection, chainQueue = options?.ChainQueue, chainConnection = options?.ChainConnection, chained = options?.Chained.Select(snapshot => Job(snapshot.Restore())).ToArray() ?? [] };
        }
    }
    private sealed class Harness : IDisposable
    {
        private readonly SqliteConnection db = new("Data Source=:memory:"); private readonly ManagedBatchOptionsSerializer codec = new(); private readonly ServiceProvider root; private readonly IServiceScope scope;
        public RecordingQueue Queue { get; } = new(); public List<BatchStarted> Started { get; } = []; public List<BatchFinished> Finished { get; } = []; public List<BatchCanceled> Canceled { get; } = [];
        public IServiceProvider Services => scope.ServiceProvider; public IBatchRepository Repository => Services.GetRequiredService<IBatchRepository>();
        public Harness()
        {
            db.Open(); root = new ServiceCollection().AddLaravelBatches().AddLaravelBus(options => options.QueueResolver = (_, connection) => { Assert.Equal("test-connection", connection); return Queue; })
                .AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(db, serializer: codec, services: provider)).BuildServiceProvider(validateScopes: true);
            scope = root.CreateScope(); ((SqliteBatchRepository)Repository).CreateRepository(); var events = Services.GetRequiredService<EventDispatcher>(); events.Listen<BatchStarted>(Started.Add); events.Listen<BatchFinished>(Finished.Add); events.Listen<BatchCanceled>(Canceled.Add);
        }
        public void Dispose() { scope.Dispose(); root.Dispose(); codec.Dispose(); db.Dispose(); Current.Value = null; }
    }
}
