using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class DatabaseQueueUnitContractTests
{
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
    private sealed class ObservedQueue(SqliteConnection connection) : DatabaseQueue(connection, clock: new Clock())
    {
        public List<IReadOnlyDictionary<string, object?>> Records { get; } = [];
        public IReadOnlyDictionary<string, object?> Record(string queue, string payload, long availableAt) => BuildDatabaseRecord(queue, payload, availableAt);
        protected override IReadOnlyDictionary<string, object?> BuildDatabaseRecord(string queue, string payload, long availableAt, int attempts = 0)
        { var record = base.BuildDatabaseRecord(queue, payload, availableAt, attempts); Records.Add(record); return record; }
    }
}
