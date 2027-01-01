using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class DatabaseQueueAfterCommitTests
{
    [Fact]
    public void OriginalBulkAfterCommitAssertionsReplay()
    {
        using var db = Open(); var codec = Codec(); var queue = new DatabaseQueue(db, codec: codec); queue.CreateRepository(); var manager = new DatabaseTransactions(db); long during = -1;
        manager.Transaction(_ => { Assert.Null(queue.BulkCommands([new MarkerCommand()])); during = queue.TotalSize(); return 0; });
        var actual = JsonSerializer.SerializeToNode(new object?[][] { ["same", during], ["count", queue.TotalSize()] });
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-inspection.json")));
        var expected = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.GetProperty("source").GetString() == "testBulkDefersAfterCommitJobsUntilTheTransactionCommits").GetProperty("assertions");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), actual));
    }
    [Fact]
    public void MixedBulkAndNestedTransactionsCaptureStateAndStartDelayAtOuterCommit()
    {
        using var db = Open(); var clock = new Clock(); var queue = new DatabaseQueue(db, clock: clock, codec: Codec()); queue.CreateRepository(); var manager = new DatabaseTransactions(db);
        var deferred = new Command { AfterCommit = true, Value = 2, Delay = 5 };
        manager.Transaction(_ =>
        {
            Assert.True(queue.BulkCommands([new Command { AfterCommit = false, Value = 1 }, deferred])); Assert.Equal(1, queue.TotalSize());
            Assert.Throws<InvalidOperationException>(() => manager.Transaction<int>(_ => { Assert.Null(queue.PushCommand(new Command { AfterCommit = true, Value = 3 })); throw new InvalidOperationException("savepoint"); }));
            manager.Transaction(_ => { Assert.Null(queue.PushCommand(new Command { AfterCommit = true, Value = 4 })); return 0; });
            deferred.Value = 99; Assert.Equal(1, queue.TotalSize()); clock.Now = clock.Now.AddSeconds(10); return 0;
        });
        Assert.Equal(3, queue.TotalSize()); var rows = queue.GetTable().OrderBy("id").Get(db); var stored = new List<int>();
        foreach (var row in rows) { using var json = JsonDocument.Parse((string)row["payload"]!); stored.Add(Assert.IsType<Command>(Codec().Decode(json.RootElement.GetProperty("data").GetProperty("command").GetString()!).Restore()).Value); }
        Assert.Equal(new[] { 1, 2, 4 }, stored); Assert.Equal(clock.Now.ToUnixTimeSeconds() + 5, rows[1]["available_at"]); Assert.Equal(clock.Now.ToUnixTimeSeconds(), rows[1]["created_at"]);
        using var payload = JsonDocument.Parse((string)rows[1]["payload"]!); Assert.Equal(clock.Now.AddSeconds(-10).ToUnixTimeSeconds(), payload.RootElement.GetProperty("createdAt").GetInt64());
    }
    [Fact]
    public void RollbackDiscardsRowsAndDeferredEventsAndPreservesOriginalFailure()
    {
        using var db = Open(); var events = new EventDispatcher(); var emitted = 0; events.Listen<LaravelDotnet.Queue.Events.JobQueued>(_ => emitted++);
        var queue = new DatabaseQueue(db, codec: Codec(), events: events); queue.CreateRepository(); var manager = new DatabaseTransactions(db); var original = new InvalidOperationException("outer"); var callbacks = new List<string>();
        Assert.Same(original, Record.Exception(() => manager.Transaction<int>(_ =>
        {
            queue.PushCommand(new Command { AfterCommit = false }); Assert.Null(queue.PushCommand(new Command { AfterCommit = true }));
            manager.AfterRollback(() => { Assert.Equal(0, queue.TotalSize()); callbacks.Add("first"); throw new Exception("callback"); }); manager.AfterRollback(() => callbacks.Add("second")); throw original;
        })));
        Assert.Equal(new[] { "first", "second" }, callbacks); Assert.Equal(0, queue.TotalSize()); Assert.Equal(1, emitted);
        Assert.Throws<InvalidOperationException>(() => manager.AfterRollback(() => { }));
    }
    [Fact]
    public void ConnectionDefaultMarkerOverrideAndPayloadEventsFollowCommitTiming()
    {
        using var db = Open(); var events = new EventDispatcher(); var emitted = 0; events.Listen<LaravelDotnet.Queue.Events.JobQueueing>(_ => emitted++);
        var queue = new DatabaseQueue(db, codec: Codec(), events: events, dispatchAfterCommit: true); queue.CreateRepository(); var manager = new DatabaseTransactions(db);
        manager.Transaction(_ => { Assert.Null(queue.Push("named")); Assert.NotNull(queue.PushCommand(new MarkerCommand { AfterCommit = false })); Assert.Null(queue.PushCommand(new MarkerCommand())); Assert.Equal(1, emitted); return 0; });
        Assert.Equal(3, queue.TotalSize()); Assert.Equal(3, emitted); Assert.NotNull(queue.Push("outside"));
    }
    private static SqliteConnection Open() { var db = new SqliteConnection("Data Source=:memory:"); db.Open(); return db; }
    [Fact]
    public void RollbackReleasesUniqueAndDebounceOwnersThroughConfiguredQueueServices()
    {
        using var db = Open(); using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope();
        var unique = scope.ServiceProvider.GetRequiredService<LaravelDotnet.Bus.UniqueLock>(); var debounce = scope.ServiceProvider.GetRequiredService<LaravelDotnet.Bus.DebounceLock>();
        var uniqueCommand = new UniqueCommand(); var debounceCommand = new DebouncedCommand(); Assert.True(unique.Acquire(uniqueCommand)); debounceCommand.DebounceOwner = debounce.Acquire(debounceCommand, 5).Owner;
        var codec = new RegisteredQueueCommandCodec().RegisterJson<UniqueCommand>("unique").RegisterJson<DebouncedCommand>("debounced");
        var queue = new DatabaseQueue(db, codec: codec, services: scope.ServiceProvider); queue.CreateRepository(); var manager = new DatabaseTransactions(db);
        Assert.Throws<InvalidOperationException>(() => manager.Transaction<int>(_ => { queue.BulkCommands([uniqueCommand, debounceCommand]); throw new InvalidOperationException("rollback"); }));
        var replacement = new UniqueCommand(); Assert.True(unique.Acquire(replacement)); unique.Release(replacement); Assert.Null(debounce.GetCurrentOwner(debounceCommand)); Assert.Equal(0, queue.TotalSize());
    }
    [Fact]
    public async Task ExplicitAmbientTransactionAdapterDefersAndDiscardsSubmissions()
    {
        using var db = Open(); var transactions = new QueueTransactions(); var queue = new DatabaseQueue(db, codec: Codec(), transactions: transactions); queue.CreateRepository();
        using (var ambient = new System.Transactions.TransactionScope(System.Transactions.TransactionScopeAsyncFlowOption.Enabled)) { Assert.Null(queue.PushCommand(new MarkerCommand())); Assert.Equal(0, queue.TotalSize()); ambient.Complete(); }
        await transactions.Completion; Assert.Equal(1, queue.TotalSize());
        using (new System.Transactions.TransactionScope(System.Transactions.TransactionScopeAsyncFlowOption.Enabled)) { Assert.Null(queue.PushCommand(new MarkerCommand())); }
        await transactions.Completion; Assert.Equal(1, queue.TotalSize());
    }
    private static RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<Command>("command").RegisterJson<MarkerCommand>("marker");
    public class Command { public bool? AfterCommit { get; set; } public int Value { get; set; } public double? Delay { get; set; } }
    public sealed class MarkerCommand : Command, IShouldQueueAfterCommit { }
    public sealed class UniqueCommand : Queueable, IShouldBeUnique, IShouldQueueAfterCommit { public string UniqueId => "unique"; }
    public sealed class DebouncedCommand : Queueable, IShouldQueueAfterCommit { public string DebounceId => "debounced"; }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026,1,1,0,0,0,TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
}
