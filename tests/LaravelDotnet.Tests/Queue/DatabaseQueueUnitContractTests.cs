using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class DatabaseQueueUnitContractTests
{
    public static IEnumerable<object?[]> LockPolicies()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-unit.json")));
        foreach (var row in fixture.RootElement.GetProperty("lockPolicies").EnumerateArray())
            yield return [row.GetProperty("driver").GetString(), row.GetProperty("version").GetString(), row.GetProperty("configuredVersion").GetString(),
                row.GetProperty("lock").ValueKind == JsonValueKind.String ? row.GetProperty("lock").GetString() : row.GetProperty("lock").GetBoolean()];
    }
    [Theory, MemberData(nameof(LockPolicies))]
    public void NativeDriverVersionAndConfiguredOverridePoliciesReplay(string driver, string version, string? configured, object expected)
    {
        using var database = Open(); var queue = new MetadataQueue(database, driver, version, configured);
        Assert.Equal(expected, queue.PopLock()); Assert.Equal(expected, queue.PopLock());
        Assert.Equal(configured is null ? 3 : 2, queue.Reads.Count);
        using var transaction = database.BeginTransaction(); using var command = queue.PopCommand("default", transaction);
        if (driver == "sqlite") Assert.DoesNotContain("FOR UPDATE", command.CommandText);
        else if (driver == "sqlsrv") { Assert.StartsWith("select top 1 * from [jobs] with(rowlock,updlock,readpast)", command.CommandText); Assert.DoesNotContain("limit", command.CommandText); }
        else Assert.EndsWith(expected is string clause ? clause : "FOR UPDATE", command.CommandText);
    }
    [Fact]
    public void OriginalCachedLockSelectionReplaysWithoutRepeatedMetadataReads()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-unit.json")));
        var expected = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.GetProperty("source").GetString() == "testGetLockForPoppingIsCached");
        using var database = Open(); var queue = new MetadataQueue(database, "mysql", "8.0.36");
        Assert.Equal(expected.GetProperty("locks").EnumerateArray().Select(value => value.GetString()), new[] { queue.PopLock(), queue.PopLock() }.Cast<string>());
        Assert.Equal(new[] { "driver", "configured-version", "server-version" }, queue.Reads);
        using var transaction = database.BeginTransaction(); using var command = queue.PopCommand("queue' OR 1=1 --", transaction);
        Assert.EndsWith("limit 1 FOR UPDATE SKIP LOCKED", command.CommandText);
        Assert.Contains("from `jobs`", command.CommandText); Assert.DoesNotContain("queue' OR", command.CommandText);
        Assert.Same(transaction, command.Transaction); Assert.Equal("queue' OR 1=1 --", command.Parameters["@queue"].Value);
        Assert.Equal(100L, command.Parameters["@now"].Value); Assert.Equal(40L, command.Parameters["@expired"].Value);
        Assert.Equal(3, queue.Reads.Count);
    }
    [Fact]
    public void ActualSqlitePopsUseTheCachedStrategyIncludingEmptyReservations()
    {
        using var database = Open(); var queue = new MetadataQueue(database, "sqlite", "3.50.0"); queue.CreateRepository();
        Assert.Null(queue.Pop()); queue.Push("handler"); var job = Assert.IsType<DatabaseJob>(queue.Pop()); job.Delete(); Assert.Null(queue.Pop());
        Assert.Equal(new[] { "driver", "configured-version", "server-version" }, queue.Reads);
        Assert.Equal(true, queue.PopLock());
    }
    [Fact]
    public void ConfiguredVersionAvoidsConnectionVersionAccess()
    {
        using var database = Open(); var queue = new MetadataQueue(database, "mysql", "unread", "8.0.36");
        Assert.Equal("FOR UPDATE SKIP LOCKED", queue.PopLock()); Assert.Equal("FOR UPDATE SKIP LOCKED", queue.PopLock());
        Assert.Equal(new[] { "driver", "configured-version" }, queue.Reads);
    }
    [Fact]
    public void OriginalRecordFieldsAndPayloadLastOrderingReplay()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-unit.json")));
        var expected = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.GetProperty("source").GetString() == "testBuildDatabaseRecordWithPayloadAtTheEnd").GetProperty("records")[0];
        using var database = Open(); var queue = new ObservedQueue(database);
        var record = queue.Record("queue", "any_payload", 0);
        Assert.Equal(expected.EnumerateObject().Select(property => property.Name), record.Keys); Assert.Equal("payload", record.Keys.Last());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(record)));
    }
    [Fact]
    public void RawDelayedBulkAndReleaseStorageUseTheSameRecordBuilder()
    {
        using var database = Open(); var queue = new ObservedQueue(database); queue.CreateRepository();
        queue.PushRaw("{\"job\":\"handler\",\"data\":null}"); queue.Later(5, "handler"); queue.Bulk(["first", "second"]);
        Assert.Equal(4, queue.Records.Count); Assert.All(queue.Records, record => Assert.Equal("payload", record.Keys.Last()));
        Assert.Equal(1767225605L, queue.Records[1]["available_at"]);
        var job = Assert.IsType<DatabaseJob>(queue.Pop()); var body = job.RawBody; job.Release(3);
        var released = queue.Records[^1]; Assert.Equal(body, released["payload"]); Assert.Equal(1, released["attempts"]); Assert.Equal(1767225603L, released["available_at"]);
        Assert.Equal(4, queue.Size());
    }
    private static SqliteConnection Open() { var connection = new SqliteConnection("Data Source=:memory:"); connection.Open(); return connection; }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(1767225600); }
    private sealed class MetadataQueue(SqliteConnection connection, string driver, string version, string? configured = null) : DatabaseQueue(connection)
    {
        public List<string> Reads { get; } = [];
        protected override string GetDatabaseDriver() { Reads.Add("driver"); return driver; }
        protected override string GetDatabaseVersion() { Reads.Add("server-version"); return version; }
        protected override string? GetConfiguredDatabaseVersion() { Reads.Add("configured-version"); return configured; }
        public object PopLock() => GetLockForPopping();
        public System.Data.Common.DbCommand PopCommand(string queue, System.Data.Common.DbTransaction transaction) => CreatePopCommand(queue, 100, transaction);
    }
    private sealed class ObservedQueue(SqliteConnection connection) : DatabaseQueue(connection, clock: new Clock())
    {
        public List<IReadOnlyDictionary<string, object?>> Records { get; } = [];
        public IReadOnlyDictionary<string, object?> Record(string queue, string payload, long availableAt) => BuildDatabaseRecord(queue, payload, availableAt);
        protected override IReadOnlyDictionary<string, object?> BuildDatabaseRecord(string queue, string payload, long availableAt, int attempts = 0)
        { var record = base.BuildDatabaseRecord(queue, payload, availableAt, attempts); Records.Add(record); return record; }
    }
}
