using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class DurableQueueCommandTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-inspection.json")));
        var selected = new[] { "testPushIncludesBatchIdInPayloadForBatchableJob", "testPushUsesPropertiesDeclaredOnChildClassOverInheritedAttributes", "testPushStillUsesAttributesDeclaredOnSameClassOverDefaultProperties", "testDelayAttributeIsRespectedWhenBulkPushing" };
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (selected.Contains(row.GetProperty("source").GetString())) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalObjectPayloadAssertionsReplay(string source, string expected)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var clock = new Clock();
        var codec = new RegisteredQueueCommandCodec().RegisterJson<BatchCommand>("batch").RegisterJson<ChildJob>("child").RegisterJson<SameClassJob>("same").RegisterJson<DelayedCommand>("delayed").RegisterJson<PlainCommand>("plain");
        var queue = new DatabaseQueue(db, clock: clock, codec: codec); queue.CreateRepository(); var assertions = new List<object?[]>();
        void Same(object? value) => assertions.Add(["same", value]); void Equal(object? value) => assertions.Add(["equal", value]);
        if (source == "testDelayAttributeIsRespectedWhenBulkPushing")
        {
            ((IQueue)queue).Bulk([new DelayedCommand(), new PlainCommand()]); var rows = queue.GetTable().OrderBy("id").Get(db); Equal(rows[0]["available_at"]); Equal(rows[1]["available_at"]);
        }
        else
        {
            queue.PushCommand(source switch { "testPushIncludesBatchIdInPayloadForBatchableJob" => (object)new BatchCommand { BatchId = "test-batch-id" }, "testPushUsesPropertiesDeclaredOnChildClassOverInheritedAttributes" => new ChildJob(), _ => new SameClassJob() });
            using var json = JsonDocument.Parse((string)queue.GetTable().Get(db).Single()["payload"]!); var payload = json.RootElement;
            if (source == "testPushIncludesBatchIdInPayloadForBatchableJob") Same(payload.GetProperty("data").GetProperty("batchId").GetString());
            else
            {
                Same(payload.GetProperty("timeout").GetInt32()); Same(payload.GetProperty("maxTries").GetInt32()); Same(payload.GetProperty("backoff").GetString()); Same(payload.GetProperty("maxExceptions").GetInt32());
                foreach (var name in new[] { "failOnTimeout", "countCrashesAsExceptions" }) { var value = payload.GetProperty(name).GetBoolean(); assertions.Add([value ? "true" : "false", value]); }
            }
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
    }
    [Fact]
    public void FreshCodecAndConnectionRestorePersistedCommandWithoutOriginalObject()
    {
        var path = Path.Combine(Path.GetTempPath(), "laravel-command-" + Guid.NewGuid().ToString("N") + ".db"); var connectionString = "Data Source=" + path + ";Pooling=False";
        try
        {
            using (var db = new SqliteConnection(connectionString)) { db.Open(); var queue = new DatabaseQueue(db, codec: new RegisteredQueueCommandCodec().RegisterJson<PlainCommand>("plain-v1")); queue.CreateRepository(); var command = new PlainCommand { Message = "captured" }; ((IQueue)queue).Push(command); command.Message = "changed"; }
            using (var db = new SqliteConnection(connectionString)) { db.Open(); var queue = new DatabaseQueue(db, codec: new RegisteredQueueCommandCodec().RegisterJson<PlainCommand>("plain-v1")); var job = Assert.IsType<DatabaseJob>(queue.Pop()); var snapshot = queue.RestoreCommand(job); var command = Assert.IsType<PlainCommand>(snapshot.Restore()); Assert.Equal("captured", command.Message); command.Message = "mutated"; Assert.Equal("captured", Assert.IsType<PlainCommand>(snapshot.Restore()).Message); job.Delete(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    [Fact]
    public void CustomSchemaRestoresPrivateStateAndRejectsUnknownAliasesAndDuplicateRegistrations()
    {
        RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().Register<PrivateCommand>("private-v1", value => JsonSerializer.SerializeToElement(value.Value()), value => new PrivateCommand(value.GetString()!));
        var body = Codec().Capture(new PrivateCommand("private")).Body; Assert.Equal("private", Assert.IsType<PrivateCommand>(Codec().Decode(body).Restore()).Value());
        Assert.Throws<InvalidOperationException>(() => new RegisteredQueueCommandCodec().Decode(body));
        Assert.Throws<InvalidOperationException>(() => Codec().RegisterJson<PrivateCommand>("other"));
        Assert.Throws<InvalidOperationException>(() => Codec().RegisterJson<PlainCommand>("private-v1"));
        Assert.Throws<InvalidOperationException>(() => Codec().Capture(new PlainCommand()));
        Assert.Throws<InvalidOperationException>(() => Codec().Decode(body.Replace("laraveldotnet-command-v1", "future-v99", StringComparison.Ordinal)));
    }
    [Fact]
    public void MissingOrFailingSchemasLeaveNoPartiallySubmittedBulkJobs()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var queue = new DatabaseQueue(db); queue.CreateRepository();
        Assert.Throws<InvalidOperationException>(() => ((IQueue)queue).Push(new PlainCommand())); Assert.Equal(0, queue.TotalSize());
        var codec = new RegisteredQueueCommandCodec().RegisterJson<PlainCommand>("plain"); var configured = new DatabaseQueue(db, codec: codec);
        Assert.Throws<InvalidOperationException>(() => ((IQueue)configured).Bulk([new PlainCommand(), new BatchCommand()])); Assert.Equal(0, configured.TotalSize());
    }
    public sealed class PlainCommand { public string Message { get; set; } = ""; }
    public sealed class BatchCommand { public string? BatchId { get; set; } }
    [Delay(15)] public sealed class DelayedCommand { }
    [Backoff(9), CountCrashesAsExceptions, FailOnTimeout, MaxExceptions(3), LaravelDotnet.Queue.Timeout(40), Tries(2)] public abstract class ParentJob { }
    public sealed class ChildJob : ParentJob { public int Backoff { get; set; } = 13; public bool CountCrashesAsExceptions { get; set; } public bool FailOnTimeout { get; set; } public int MaxExceptions { get; set; } = 11; public int Timeout { get; set; } = 1700; public int Tries { get; set; } = 7; }
    [Backoff(9), CountCrashesAsExceptions, FailOnTimeout, MaxExceptions(3), LaravelDotnet.Queue.Timeout(40), Tries(2)]
    public sealed class SameClassJob { public int Backoff { get; set; } = 13; public bool CountCrashesAsExceptions { get; set; } public bool FailOnTimeout { get; set; } public int MaxExceptions { get; set; } = 11; public int Timeout { get; set; } = 1700; public int Tries { get; set; } = 7; }
    private sealed class PrivateCommand(string value) { public string Value() => value; }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026,1,1,0,0,0,TimeSpan.Zero); }
}
