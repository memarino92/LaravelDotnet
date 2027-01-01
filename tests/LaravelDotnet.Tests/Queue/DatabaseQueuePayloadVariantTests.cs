using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class DatabaseQueuePayloadVariantTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-inspection.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            if (row.GetProperty("source").GetString() == "testPushProperlyPushesJobOntoDatabase") yield return [row.GetProperty("variant").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalProviderAssertionsReplay(string variant, string expected)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var queue = new DatabaseQueue(db, codec: Codec()) { UuidFactory = () => "00000000-0000-4000-8000-000000000001" }; queue.CreateRepository();
        switch (variant) { case "object": queue.PushCommand(new MyTestJob()); break; case "closure": queue.PushCommand((Func<int>)ReturnZero); break; case "handler": queue.Push("foo", new[] { "data" }); break; default: throw new InvalidOperationException(variant); }
        var row = queue.GetTable().Get(db).Single(); using var json = JsonDocument.Parse((string)row["payload"]!); var payload = json.RootElement;
        var display = variant switch { "object" => "MyTestJob", "closure" => "Closure", _ => "foo" }; var handler = variant == "handler" ? "foo" : "CallQueuedHandler";
        Assert.Contains(display, payload.GetProperty("displayName").GetString()); Assert.Contains(handler, payload.GetProperty("job").GetString()); Assert.Null(row["reserved_at"]); Assert.IsType<long>(row["available_at"]);
        var actual = new object?[][] { ["same", payload.GetProperty("uuid").GetString()], ["contains", display], ["contains", handler], ["same", row["queue"]], ["equal", row["attempts"]], ["null", true], ["numeric", true] };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(actual)), variant);
    }
    [Fact]
    public async Task RegisteredClosureSchemaRestoresAndExecutesFromFreshRegistryForDelayedAndBulkPaths()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var producer = new DatabaseQueue(db, codec: Codec()); producer.CreateRepository();
        ((IQueue)producer).Later(0, (Func<int>)ReturnZero); ((IQueue)producer).Bulk([(Func<int>)ReturnZero, new MyTestJob()]);
        var consumer = new DatabaseQueue(db, codec: Codec()); using var services = new ServiceCollection().AddLaravelBus().BuildServiceProvider();
        var restored = new List<Type>();
        while (consumer.Pop() is { } job)
        {
            var snapshot = consumer.RestoreCommand(job); restored.Add(snapshot.CommandType); await new CallQueuedHandler(services).CallAsync(job, snapshot); Assert.True(job.IsDeleted);
            if (job.ResolvedJob is CallQueuedClosure closure) Assert.Equal(0, ((Func<int>)closure.Closure)());
        }
        Assert.Equal(new[] { typeof(CallQueuedClosure), typeof(CallQueuedClosure), typeof(MyTestJob) }, restored); Assert.Equal(0, consumer.TotalSize());
    }
    [Fact]
    public void PreviousCommandMarkerRemainsReadableAndUnregisteredCallbacksFailBeforeInsertion()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var queue = new DatabaseQueue(db, codec: Codec()); queue.CreateRepository();
        queue.PushCommand(new MyTestJob()); var row = queue.GetTable().Get(db).Single(); var payload = JsonNode.Parse((string)row["payload"]!)!; payload["job"] = "LaravelDotnet.Queue.Command";
        queue.Clear(); queue.PushRaw(payload.ToJsonString()); var job = Assert.IsType<DatabaseJob>(queue.Pop()); Assert.IsType<MyTestJob>(queue.RestoreCommand(job).Restore()); job.Delete();
        Assert.Throws<InvalidOperationException>(() => queue.PushCommand((Func<int>)(() => 1))); Assert.Equal(0, queue.TotalSize());
    }
    private static int ReturnZero() => 0;
    private static RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<MyTestJob>("test-job-v1").Register<CallQueuedClosure>("return-zero-v1", value =>
    {
        if (!value.Closure.Equals((Func<int>)ReturnZero)) throw new InvalidOperationException("This schema only registers the known return-zero callback.");
        return JsonSerializer.SerializeToElement<object?>(null);
    }, _ => new CallQueuedClosure((Func<int>)ReturnZero));
    public sealed class MyTestJob { public int Handle() => 0; }
}
