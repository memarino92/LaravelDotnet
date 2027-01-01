using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.Bus;
using LaravelDotnet.Database;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class WorkerChainedBatchIntegrationTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "worker-chains.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (row.TryGetProperty("phase", out var phase) && phase.GetString() == "batches") yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task OriginalChainedBatchAssertionsReplay(string source, string expected)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var recorder = new Recorder(); var reports = new Reports();
        using var root = Services(db, recorder, reports); using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var queue = (DatabaseQueue)services.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); ((SqliteBatchRepository)services.GetRequiredService<IBatchRepository>()).CreateRepository();
        services.GetRequiredService<BatchCallbackRegistry>().Register("batch-failed", consuming => (Action<Batch, Exception?>)((_, _) => consuming.GetRequiredService<Recorder>().Failures.Add("batch failed")));
        services.GetRequiredService<ChainCatchCallbackRegistry>().Register("chain-failed", consuming => (Action<Exception?>)(_ => consuming.GetRequiredService<Recorder>().Failures.Add("chain failed")));
        var bus = services.GetRequiredService<BusDispatcher>(); var other = source == "testBatchInChainUsesCorrectQueue"; Command Job(string name, string mode = "", int times = 0) { var command = new Command { Name = name, Mode = mode, Times = times }; if (other) command.OnQueue("other"); return command; }
        if (source is "testChainJobsCanBePrependedBatch" or "testChainJobsCanBeAppendedBatch")
            bus.Chain(new object[] { Job("j1", source == "testChainJobsCanBePrependedBatch" ? "prepend" : "append"), Job("j2") }).Dispatch();
        else
        {
            var failures = source is "testBatchCatchCallbacks" or "testChainBatchFailureAllowed" or "testChainBatchFailureNotAllowed";
            var dynamic = source is "testDynamicBatchCanBeAddedToChain" or "testChainBatchChain" or "testChainBatchChainBatch";
            var jobs = new List<object>();
            if (source is "testChainBatchChain" or "testChainBatchChainBatch")
                jobs.Add(source == "testChainBatchChainBatch" ? new object[] { Job("bc1"), Job("bc2"), bus.Batch(new object[] { Job("bb1"), Job("bb2") }) } : new object[] { Job("bc1"), Job("bc2") });
            if (source == "testBatchCatchCallbacks") jobs.Add(Job("fb1", "fail"));
            else { jobs.Add(Job("b1")); jobs.Add(Job("b2", failures ? "fail" : "", dynamic ? 4 : 0)); jobs.Add(Job("b3")); if (!failures) jobs.Add(Job("b4")); }
            var batch = bus.Batch(jobs).WithName("reference batch"); if (other) batch.OnQueue("other");
            if (failures) batch.Catch(BatchCallback.Named("batch-failed")).AllowFailures(source == "testChainBatchFailureAllowed");
            var chain = bus.Chain(new object[] { Job("c1"), Job("c2"), batch, Job("c3") }); if (failures) chain.Catch(ChainCatchCallback.Named("chain-failed")); chain.Dispatch();
        }
        var worker = services.GetRequiredService<Worker>(); Assert.Equal(0, await worker.DaemonAsync("database", other ? "other" : "default", new WorkerOptions { StopWhenEmpty = true, Memory = 0, Sleep = 0, Timeout = 0, MaxJobs = 100 }));
        Assert.Equal(WorkerStopReason.QueueEmpty, worker.LastStopReason); Assert.Empty(reports.Errors); Assert.Equal(0, queue.TotalSize());
        var assertions = new List<object?[]> { new object?[] { "equals", recorder.Results } };
        if (source is "testDynamicBatchCanBeAddedToChain" or "testChainBatchChain" or "testChainBatchChainBatch") assertions.Add(["count", recorder.Results.Count]);
        if (source is "testBatchCatchCallbacks" or "testChainBatchFailureAllowed" or "testChainBatchFailureNotAllowed") assertions.Add(["equals", recorder.Failures]);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source + "\n" + JsonSerializer.Serialize(assertions));
    }
    [Fact]
    public void BatchCountersAndQueueRowsShareRollbackSavepointsAndCommitCallbacks()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var root = Services(db, new Recorder(), new Reports()); using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var queue = (DatabaseQueue)services.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); var repository = (SqliteBatchRepository)services.GetRequiredService<IBatchRepository>(); repository.CreateRepository(); var batch = repository.Store();
        Assert.Throws<InvalidOperationException>(() => repository.Transaction<int>(() => { repository.IncrementTotalJobs(batch.Id, 1); queue.PushCommand(new Command()); throw new InvalidOperationException("rollback"); }));
        Assert.Equal(0, queue.TotalSize()); Assert.Equal(0, repository.Find(batch.Id)!.TotalJobs);
        var outer = new DatabaseTransactions(db);
        Assert.Throws<InvalidOperationException>(() => outer.Transaction<int>(_ => { repository.Transaction(() => { repository.IncrementTotalJobs(batch.Id, 1); queue.PushCommand(new Command()); return 0; }); Assert.Equal(1, repository.Find(batch.Id)!.TotalJobs); throw new InvalidOperationException("outer rollback"); }));
        Assert.Equal(0, queue.TotalSize()); Assert.Equal(0, repository.Find(batch.Id)!.TotalJobs);
        repository.Transaction(() => { repository.IncrementTotalJobs(batch.Id, 1); queue.PushCommand(new Command().AfterCommitDispatch()); Assert.Equal(0, queue.TotalSize()); return 0; });
        Assert.Equal(1, queue.TotalSize()); Assert.Equal(1, repository.Find(batch.Id)!.TotalJobs);
        repository.Transaction(() => { repository.IncrementTotalJobs(batch.Id, 3); queue.PushCommand(new Command().AfterCommitDispatch()); repository.RollBack(); return 0; });
        Assert.Equal(1, queue.TotalSize()); Assert.Equal(1, repository.Find(batch.Id)!.TotalJobs);
    }
    [Fact]
    public void BuiltInBatchSchemaRejectsUnknownJobsAndDelegatesBeforeInsertionAndAllowsExplicitSchemas()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var services = new ServiceCollection().BuildServiceProvider(); var codec = Codec(); var queue = new DatabaseQueue(db, codec: codec); queue.CreateRepository();
        var unknown = new ChainedBatch(new PendingBatch(services, new object[] { new MissingBatchCommand() })); Assert.Throws<InvalidOperationException>(() => queue.BulkCommands(new object[] { new Command(), unknown })); Assert.Equal(0, queue.TotalSize());
        var batch = new PendingBatch(services, new object[] { new Command() }).WithName("explicit").Then((Action)(() => { })); Assert.Throws<ArgumentException>(() => codec.Capture(new ChainedBatch(batch)));
        Assert.Throws<InvalidOperationException>(() => Codec().RegisterJson<Command>("laraveldotnet.chained-batch-v1"));
        var custom = Codec().Register<ChainedBatch>("application-batch", value => JsonSerializer.SerializeToElement(value.Name), data => new ChainedBatch(new PendingBatch(services, Array.Empty<object>()).WithName(data.GetString()!)));
        var body = custom.Capture(new ChainedBatch(batch)).Body; Assert.Contains("application-batch", body); Assert.Equal("explicit", Assert.IsType<ChainedBatch>(custom.Decode(body).Restore()).Name);
    }
    private sealed class MissingBatchCommand : Queueable, IBatchable { public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } }
    internal static RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<Command>("batch-command");
    private static ServiceProvider Services(SqliteConnection db, Recorder recorder, Reports reports) => new ServiceCollection().AddSingleton(recorder).AddSingleton<IQueueExceptionReporter>(reports).AddLaravelBatches().AddLaravelDatabaseQueue(_ => db, _ => Codec()).AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(db, services: provider)).BuildServiceProvider(validateScopes: true);
    public sealed class Recorder { public List<string> Results { get; } = []; public List<string> Failures { get; } = []; }
    private sealed class Reports : IQueueExceptionReporter { public List<Exception> Errors { get; } = []; public void Report(Exception error) => Errors.Add(error); }
    public sealed class Command : Queueable, IShouldQueue, IBatchable, IInteractsWithQueue
    {
        public string Name { get; set; } = ""; public string Mode { get; set; } = ""; public int Times { get; set; } public string? BatchId { get; set; }
        [JsonIgnore] public BatchFake? FakeBatch { get; set; } [JsonIgnore] public QueueJob? Job { get; set; }
        public void Handle(IServiceProvider services, Recorder recorder)
        {
            if (Mode == "fail") { this.Fail(); return; }
            if (Mode is "prepend" or "append")
            {
                var batch = services.GetRequiredService<BusDispatcher>().Batch(new object[] { new Command { Name = "b1" }, new Command { Name = "b2" } });
                if (Mode == "prepend") PrependToChain(batch); else AppendToChain(batch);
            }
            if (Times > 0) this.Batch(services)!.Add(Enumerable.Range(0, Times).Select(index => new Command { Name = Name + "-" + index }).ToArray());
            recorder.Results.Add(Name);
        }
    }
}
