using System.Collections;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public sealed class BatchRepositoryReferenceTests
{
    private static readonly TimeProvider Clock = new FixedClock();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "batch-repository.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void RepositoryMatchesLaravel(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var repository = new SqliteBatchRepository(db, clock: Clock); repository.CreateRepository();
        if (source.StartsWith("test_", StringComparison.Ordinal))
        {
            var batch = repository.Store(); var assertions = new List<object?>();
            switch (source)
            {
                case "test_processed_jobs_can_be_calculated": batch.TotalJobs = 10; batch.PendingJobs = 4; assertions.Add(batch.ProcessedJobs()); assertions.Add(batch.Progress()); break;
                case "test_batch_can_be_cancelled": batch.Cancel(); assertions.Add(batch.Fresh()!.Cancelled()); Assert.False(batch.Cancelled()); break;
                case "test_batch_can_be_deleted": batch.Delete(); assertions.Add(batch.Fresh()); break;
                case "test_batch_state_can_be_inspected":
                    assertions.Add(batch.Finished()); batch.FinishedAt = Clock.GetUtcNow(); assertions.Add(batch.Finished());
                    batch.Options["progress"] = Array.Empty<object?>(); assertions.Add(batch.HasProgressCallbacks()); batch.Options["progress"] = new object?[] { 1 }; assertions.Add(batch.HasProgressCallbacks());
                    batch.Options["then"] = Array.Empty<object?>(); assertions.Add(batch.HasThenCallbacks()); batch.Options["then"] = new object?[] { 1 }; assertions.Add(batch.HasThenCallbacks());
                    assertions.Add(batch.AllowsFailures()); batch.Options["allowFailures"] = true; assertions.Add(batch.AllowsFailures());
                    assertions.Add(batch.HasFailures()); batch.FailedJobs = 1; assertions.Add(batch.HasFailures());
                    batch.Options["catch"] = Array.Empty<object?>(); assertions.Add(batch.HasCatchCallbacks()); batch.Options["catch"] = new object?[] { 1 }; assertions.Add(batch.HasCatchCallbacks());
                    assertions.Add(batch.Cancelled()); batch.CancelledAt = Clock.GetUtcNow(); assertions.Add(batch.Cancelled());
                    Assert.IsType<string>(JsonSerializer.Serialize(batch.JsonSerialize())); assertions.Add("string"); break;
                default: throw new InvalidOperationException();
            }
            AssertJson(row.GetProperty("assertions"), assertions); return;
        }
        if (source == "accounting-sequences")
        {
            Insert(db, "batch");
            foreach (var step in row.GetProperty("events").EnumerateArray())
            {
                var operation = step.GetProperty("operation"); UpdatedBatchJobCounts? counts = null;
                switch (operation[0].GetString())
                {
                    case "increment": repository.IncrementTotalJobs("batch", operation[1].GetInt64()); break;
                    case "fail": counts = repository.IncrementFailedJobs("batch", operation[1].GetString()!); break;
                    case "success": counts = repository.DecrementPendingJobs("batch", operation[1].GetString()!); break;
                    case "finish": repository.MarkAsFinished("batch"); break;
                    case "cancel": repository.Cancel("batch"); break;
                    case "delete": repository.Delete("batch"); break;
                    default: throw new InvalidOperationException();
                }
                AssertJson(step.GetProperty("counts"), counts is null ? null : new { pending = counts.PendingJobs, failed = counts.FailedJobs });
                AssertJson(step.GetProperty("state"), State(repository.Find("batch")));
            }
        }
        else if (source == "pagination")
        {
            foreach (var id in new[] { "a", "b", "c", "d" }) Insert(db, id);
            AssertJson(row.GetProperty("ids"), repository.Get(row.GetProperty("limit").GetInt32(), row.GetProperty("before").GetString()).Select(batch => batch.Id).ToArray());
        }
        else if (source == "pruning")
        {
            foreach (var id in new[] { "a", "b", "c" }) Insert(db, id);
            using (var command = db.CreateCommand()) { command.CommandText = "UPDATE job_batches SET finished_at=100 WHERE id IN ('a','b'); UPDATE job_batches SET cancelled_at=100 WHERE id='b'"; command.ExecuteNonQuery(); }
            var before = DateTimeOffset.FromUnixTimeSeconds(row.GetProperty("before").GetInt64());
            var deleted = row.GetProperty("method").GetString() switch { "prune" => repository.Prune(before), "pruneUnfinished" => repository.PruneUnfinished(before), "pruneCancelled" => repository.PruneCancelled(before), _ => throw new InvalidOperationException() };
            Assert.Equal(row.GetProperty("count").GetInt64(), deleted); AssertJson(row.GetProperty("remaining"), repository.Get().Select(batch => batch.Id).ToArray());
        }
        else if (source == "option-storage")
        {
            Insert(db, "batch"); using var command = db.CreateCommand(); command.CommandText = "UPDATE job_batches SET options=@raw"; command.Parameters.AddWithValue("@raw", (object?)row.GetProperty("raw").GetString() ?? DBNull.Value); command.ExecuteNonQuery();
            if (row.GetProperty("error").ValueKind != JsonValueKind.Null) Assert.Throws<InvalidDataException>(() => repository.Find("batch"));
            else if (row.GetProperty("options").ValueKind == JsonValueKind.Array) Assert.Empty(repository.Find("batch")!.Options);
            else AssertJson(row.GetProperty("options"), Normalize(repository.Find("batch")!.Options));
        }
        else if (source == "rollback")
        {
            Insert(db, "batch"); Assert.Throws<InvalidOperationException>(() => repository.Transaction<int>(() => { repository.IncrementTotalJobs("batch", 5); throw new InvalidOperationException(); }));
            AssertJson(row.GetProperty("state"), State(repository.Find("batch")));
        }
        else throw new InvalidOperationException("Unhandled native case.");
    }
    [Fact]
    public void StoresDurableOptionsAndUsesAnApplicationOwnedConnection()
    {
        var file = Path.Combine(Path.GetTempPath(), "laravel-batches-" + Guid.NewGuid().ToString("N") + ".sqlite");
        try
        {
            using (var db = new SqliteConnection($"Data Source={file};Pooling=False"))
            {
                db.Open(); var repository = new SqliteBatchRepository(db, "jobs\"batch", Clock, () => "fixed"); repository.CreateRepository();
                var batch = repository.Store("import", new Dictionary<string, object?> { ["allowFailures"] = true, ["nested"] = new object?[] { "a", 42L } });
                Assert.Equal("fixed", batch.Id); Assert.Equal(Clock.GetUtcNow(), batch.CreatedAt); Assert.True(batch.AllowsFailures());
                repository.IncrementTotalJobs(batch.Id, 4); repository.IncrementFailedJobs(batch.Id, "retry");
                Assert.Equal(System.Data.ConnectionState.Open, db.State);
            }
            using var reopened = new SqliteConnection($"Data Source={file};Pooling=False"); reopened.Open(); var stored = new SqliteBatchRepository(reopened, "jobs\"batch").Find("fixed")!;
            Assert.Equal("import", stored.Name); Assert.Equal(4, stored.PendingJobs); Assert.Equal(new[] { "retry" }, stored.FailedJobIds); Assert.True(stored.AllowsFailures());
            var nested = Assert.IsAssignableFrom<PhpValueArray>(stored["nested"]); Assert.Equal("a", nested[0L]); Assert.Equal(42L, nested[1L]);
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }
    [Fact]
    public void NestedTransactionsRollbackSavepointsAndExplicitRollbackAbortsTheWholeUnit()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var repository = new SqliteBatchRepository(db, clock: Clock, createId: () => "batch"); repository.CreateRepository(); repository.Store();
        Assert.Equal(42, repository.Transaction(() =>
        {
            repository.IncrementTotalJobs("batch", 3);
            Assert.Throws<InvalidOperationException>(() => repository.Transaction<int>(() => { repository.IncrementTotalJobs("batch", 9); throw new InvalidOperationException(); }));
            Assert.Equal(3, repository.Find("batch")!.TotalJobs); return 42;
        }));
        repository.Transaction(() => { repository.IncrementTotalJobs("batch", 5); repository.Transaction(() => { repository.RollBack(); return 0; }); return 0; });
        Assert.Equal(3, repository.Find("batch")!.TotalJobs); repository.RollBack();
        repository.IncrementTotalJobs("batch", 1); Assert.Equal(4, repository.Find("batch")!.TotalJobs);
    }
    [Fact]
    public void PrunesAcrossChunksAndPreservesExactBoundaries()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var repository = new SqliteBatchRepository(db, clock: Clock); repository.CreateRepository();
        using var command = db.CreateCommand(); command.CommandText = "WITH RECURSIVE n(x) AS (SELECT 1 UNION ALL SELECT x+1 FROM n WHERE x<2005) INSERT INTO job_batches SELECT CAST(x AS TEXT),'batch',0,0,0,'[]','a:0:{}',100,NULL,100 FROM n"; command.ExecuteNonQuery();
        Assert.Equal(0, repository.Prune(DateTimeOffset.FromUnixTimeSeconds(100))); Assert.Equal(2005, repository.Prune(DateTimeOffset.FromUnixTimeSeconds(101))); Assert.Empty(repository.Get());
    }
    [Fact]
    public void MissingAndCorruptRecordsHaveExplicitBehaviorAndDefaultIdsAreOrderedUuids()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var repository = new SqliteBatchRepository(db, clock: Clock); repository.CreateRepository();
        var first = repository.Store(); var second = repository.Store(); Assert.True(Guid.TryParse(first.Id, out var id)); Assert.Equal(7, id.Version); Assert.NotEqual(first.Id, second.Id);
        Assert.Null(repository.Find("missing")); repository.Cancel("missing"); repository.Delete("missing"); repository.IncrementTotalJobs("missing", 1);
        Assert.Throws<KeyNotFoundException>(() => repository.IncrementFailedJobs("missing", "job"));
        using var command = db.CreateCommand(); command.CommandText = "UPDATE job_batches SET options='broken'"; command.ExecuteNonQuery(); Assert.Throws<InvalidDataException>(() => repository.Find(first.Id));
    }
    [Fact]
    public void AtomicCountersSurviveTwoIndependentConnections()
    {
        var file = Path.Combine(Path.GetTempPath(), "laravel-batch-race-" + Guid.NewGuid().ToString("N") + ".sqlite");
        try
        {
            using var first = new SqliteConnection($"Data Source={file};Pooling=False"); using var second = new SqliteConnection($"Data Source={file};Pooling=False"); first.Open(); second.Open();
            var left = new SqliteBatchRepository(first, clock: Clock, createId: () => "batch"); var right = new SqliteBatchRepository(second, clock: Clock);
            left.CreateRepository(); left.Store(); left.IncrementTotalJobs("batch", 40);
            Parallel.Invoke(() => { for (var index = 0; index < 20; index++) left.DecrementPendingJobs("batch", "a"); }, () => { for (var index = 0; index < 20; index++) right.DecrementPendingJobs("batch", "b"); });
            Assert.Equal(0, left.Find("batch")!.PendingJobs);
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }
    [Fact]
    public void UnsupportedOptionsDoNotLeavePartiallyStoredBatchesAndCapturedMetadataHasNoRuntimeConnection()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var repository = new SqliteBatchRepository(db, clock: Clock, createId: () => "batch"); repository.CreateRepository();
        Assert.Throws<ArgumentException>(() => repository.Store(options: new Dictionary<string, object?> { ["callback"] = (Action)(() => { }) })); Assert.Empty(repository.Get());
        var stored = repository.Store(); var restored = Assert.IsType<Batch>(new LaravelDotnet.Queue.QueueCommandSerializer().Capture(stored).Restore());
        Assert.Equal(stored.Id, restored.Id); Assert.Throws<InvalidOperationException>(() => restored.Fresh()); Assert.NotNull(stored.Fresh());
    }
    [Fact]
    public void ConnectionsCanBeReplacedOutsideAnActiveTransaction()
    {
        using var first = new SqliteConnection("Data Source=:memory:"); using var second = new SqliteConnection("Data Source=:memory:"); first.Open(); second.Open();
        var repository = new SqliteBatchRepository(first); repository.CreateRepository(); repository.Store("first"); Assert.Same(first, repository.GetConnection());
        repository.Transaction(() => { Assert.Throws<InvalidOperationException>(() => repository.SetConnection(second)); return 0; });
        repository.SetConnection(second); Assert.Same(second, repository.GetConnection()); repository.CreateRepository(); Assert.Empty(repository.Get());
        repository.SetConnection(first); Assert.Single(repository.Get());
    }
    private static void Insert(SqliteConnection db, string id)
    {
        using var command = db.CreateCommand(); command.CommandText = "INSERT INTO job_batches VALUES (@id,'reference',0,0,0,'[]',@options,100,NULL,NULL)"; command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@options", new PhpBatchOptionsSerializer().Serialize(new Dictionary<string, object?> { ["allowFailures"] = true, ["nested"] = new Dictionary<string, object?> { ["value"] = 42L } })); command.ExecuteNonQuery();
    }
    private static object? State(Batch? batch) => batch is null ? null : new { id = batch.Id, name = batch.Name, total = batch.TotalJobs, pending = batch.PendingJobs, failed = batch.FailedJobs, failedIds = batch.FailedJobIds, options = Normalize(batch.Options), created = batch.CreatedAt.ToUnixTimeSeconds(), cancelled = batch.Cancelled(), finished = batch.Finished() };
    private static object? Normalize(object? value) => value switch { PhpValueArray array when array.Select((pair, index) => Equals(pair.Key, (long)index)).All(value => value) => array.Select(pair => Normalize(pair.Value)).ToArray(), PhpValueArray array => array.ToDictionary(pair => pair.Key.ToString()!, pair => Normalize(pair.Value)), IReadOnlyDictionary<string, object?> map => map.ToDictionary(pair => pair.Key, pair => Normalize(pair.Value)), _ => value };
    private static void AssertJson(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + expected + "\nActual: " + JsonSerializer.Serialize(actual));
    private sealed class FixedClock : TimeProvider { public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(100); }
}
