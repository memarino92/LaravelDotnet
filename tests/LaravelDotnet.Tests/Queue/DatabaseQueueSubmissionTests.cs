using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Tests.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class DatabaseQueueSubmissionTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-inspection.json")));
        var selected = new[] { "testCustomPayloadIsExposedOnInspectedJob", "testJobPayloadIsAvailableOnEvents", "testDelayedPushProperlyPushesJobOntoDatabase", "testBulkBatchPushesOntoDatabase" };
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (selected.Contains(row.GetProperty("source").GetString())) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalSubmissionAssertionsReplay(string source, string expected)
    {
        using var inner = new SqliteConnection("Data Source=:memory:"); inner.Open(); using var db = new CountingDbConnection(inner);
        var clock = new Clock(); var events = new EventDispatcher(); var queue = new DatabaseQueue(db, clock: clock, events: events); queue.CreateRepository();
        var assertions = new List<object?[]>(); void Same(object? value) => assertions.Add(["same", value is JsonElement json ? json.Clone() : value]); void Equal(object? value) => assertions.Add(["equal", value]);
        switch (source)
        {
            case "testCustomPayloadIsExposedOnInspectedJob":
                SyncQueue.CreatePayloadUsing((_, _, _) => new Dictionary<string, object?> { ["context"] = new { tenant = "acme" } });
                try { queue.Push("MyJob", Array.Empty<object>()); Same(queue.PendingJobs().Single().Payload.GetProperty("context")); } finally { DatabaseQueue.CreatePayloadUsing(null); }
                break;
            case "testJobPayloadIsAvailableOnEvents":
                JobQueueing? queueing = null; JobQueued? queued = null; events.Listen<JobQueueing>(value => queueing = value); events.Listen<JobQueued>(value => queued = value);
                queue.UuidFactory = () => "expected-job-uuid"; queue.Push("MyJob", new { laravel = "Framework" });
                foreach (var payload in new[] { queueing!.Payload(), queued!.Payload() }) { Assert.Equal(JsonValueKind.Object, payload.ValueKind); assertions.Add(["array", true]); Same(payload.GetProperty("uuid").GetString()); }
                break;
            case "testDelayedPushProperlyPushesJobOntoDatabase":
                queue.Later(10, "foo", new[] { "data" }); var row = queue.GetTable().Get(db).Single(); using (var json = JsonDocument.Parse((string)row["payload"]!))
                { Same(row["queue"]); Same(json.RootElement.GetProperty("job").GetString()); Same(json.RootElement.GetProperty("data")); Same(json.RootElement.GetProperty("delay").GetInt64()); Equal(row["attempts"]); Assert.Null(row["reserved_at"]); assertions.Add(["null", true]); Equal(row["available_at"]); }
                break;
            case "testBulkBatchPushesOntoDatabase":
                var next = 0; queue.UuidFactory = () => "uuid-" + ++next; queue.Bulk(new[] { "foo", "bar" }, new[] { "data" }, "queue");
                var rows = queue.GetTable().OrderBy("id").Get(db); Same(db.InsertCount); assertions.Add(["count", rows.Count]);
                foreach (var stored in rows) { using var json = JsonDocument.Parse((string)stored["payload"]!); Same(stored["queue"]); Same(json.RootElement.GetProperty("uuid").GetString()); Same(json.RootElement.GetProperty("job").GetString()); Same(json.RootElement.GetProperty("data")); Equal(stored["attempts"]); Assert.Null(stored["reserved_at"]); assertions.Add(["null", true]); Equal(stored["available_at"]); Equal(stored["created_at"]); }
                break;
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
    }
    [Fact]
    public void QueueingPrecedesInsertionAndQueuedCarriesStoredIdAndDetachedPayload()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var events = new EventDispatcher(); var queue = new DatabaseQueue(db, events: events) { ConnectionName = "database" }; queue.CreateRepository();
        var order = new List<string>(); JobQueued? queued = null;
        events.Listen<JobQueueing>(value => { Assert.Equal(0, queue.Size()); Assert.Null(value.Queue); Assert.Equal("database", value.ConnectionName); order.Add("before"); });
        events.Listen<JobQueued>(value => { Assert.Equal(1, queue.Size()); queued = value; order.Add("after"); });
        var id = queue.Push("Mail@Send", null); Assert.Equal(new[] { "before", "after" }, order); Assert.Equal(id, queued!.Id);
        var payload = queued.Payload(); Assert.Equal("Mail", payload.GetProperty("displayName").GetString()); Assert.Equal(JsonValueKind.Null, payload.GetProperty("data").ValueKind);
    }
    [Fact]
    public void AbsoluteDelayUsesUnixSecondBoundariesAndFailedInsertOmitsQueuedEvent()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var clock = new Clock { Now = new DateTimeOffset(2026,1,1,0,0,0,TimeSpan.Zero).AddMilliseconds(500) }; var events = new EventDispatcher(); var count = 0;
        events.Listen<JobQueued>(_ => count++); var queue = new DatabaseQueue(db, clock: clock, events: events); queue.CreateRepository();
        queue.Later(clock.Now.AddMilliseconds(500), "foo"); Assert.Equal(1, queue.DelayedSize());
        Assert.Equal(1, queue.DelayedJobs().Single().Payload.GetProperty("delay").GetInt64());
        using (var trigger = db.CreateCommand()) { trigger.CommandText = "CREATE TRIGGER deny_insert BEFORE INSERT ON jobs BEGIN SELECT RAISE(ABORT,'denied'); END"; trigger.ExecuteNonQuery(); }
        Assert.Throws<SqliteException>(() => queue.Push("foo")); Assert.Equal(1, count);
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026,1,1,0,0,0,TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
}
