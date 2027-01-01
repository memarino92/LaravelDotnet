using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class SqsQueueSubmissionTests
{
    internal static bool IsReferenceCase(string source) => source.StartsWith("testPushProperly", StringComparison.Ordinal) || source.StartsWith("testDelayedPush", StringComparison.Ordinal) || source.StartsWith("testPendingDispatch", StringComparison.Ordinal) || source.StartsWith("testDelayedPendingDispatch", StringComparison.Ordinal) || source == "testJobObjectCanBeSerializedOntoSqsFifoQueueWithDeduplicator";
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqs-queue.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (IsReferenceCase(row.GetProperty("source").GetString()!)) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    internal static RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<Command>("plain").RegisterJson<GroupCommand>("group").RegisterJson<DedupCommand>("dedup");
    [Theory, MemberData(nameof(Cases))]
    public void OriginalSubmissionAssertionsReplay(string source, string expected)
    {
        const string messageId = "e3cd03ee-59a3-4ad8-b0aa-ee2e3808ac81"; const string prefix = "https://sqs.someregion.amazonaws.com/1234567891011/";
        var observations = new List<object?[]>(); using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler);
        var fifo = source.Contains("Fifo", StringComparison.Ordinal); var queueName = fifo ? "emails.fifo" : "emails"; var pending = source.Contains("PendingDispatch", StringComparison.Ordinal); var serialized = source.StartsWith("testJobObject", StringComparison.Ordinal);
        var stringJob = source.Contains("JobString", StringComparison.Ordinal) || source is "testDelayedPushWithDateTimeProperlyPushesJobOntoSqs" or "testDelayedPushProperlyPushesJobOntoSqs" or "testPushProperlyPushesJobOntoSqs";
        var callback = source.EndsWith("WithDeduplicator", StringComparison.Ordinal); var dedupMethod = source.EndsWith("WithDeduplicationId", StringComparison.Ordinal);
        Command command = callback || dedupMethod ? new DedupCommand() : source.Contains("MessageGroupMethod", StringComparison.Ordinal) || source.Contains("MessageGroupProperty", StringComparison.Ordinal) || source.Contains("EmptyMessageGroup", StringComparison.Ordinal) ? new GroupCommand() : new Command();
        if (!stringJob && (fifo || source.Contains("FairQueue", StringComparison.Ordinal)) && !source.Contains("WithoutMessageGroup", StringComparison.Ordinal) && !source.Contains("EmptyMessageGroup", StringComparison.Ordinal) && !source.EndsWith("WithMessageGroupMethod", StringComparison.Ordinal)) command.OnGroup("group-1");
        if (command is GroupCommand group) { group.Empty = source.Contains("EmptyMessageGroup", StringComparison.Ordinal); group.ThrowOnCall = source.Contains("PropertyOverridingMethod", StringComparison.Ordinal); }
        if (command is DedupCommand deduplicated) deduplicated.ThrowOnCall = callback;
        if (callback) command.WithDeduplicator(QueueDeduplicators.Named("constant", new { Id = "deduplication-id-1" }));
        using var root = new ServiceCollection().AddSingleton<TimeProvider>(new Clock()).AddLaravelSqsQueue(_ => client, _ => Codec(), defaultQueue: queueName, prefix: prefix).BuildServiceProvider(validateScopes: true);
        root.GetRequiredService<QueueDeduplicatorRegistry>().Register("constant", (currentServices, state, payload, name) => { Assert.Equal(queueName, name); using var document = JsonDocument.Parse(payload); Assert.True(document.RootElement.TryGetProperty("data", out var data)); return state.GetProperty("Id").GetString(); });
        using var scope = root.CreateScope(); var transport = Assert.IsType<SqsQueue>(scope.ServiceProvider.GetRequiredService<QueueManager>().Connection()); transport.DeduplicationIdFactory = () => "deduplication-id-1";
        handler.Observe = (operation, body) =>
        {
            observations.Add(["same", operation]); var payload = body["MessageBody"]!.GetValue<string>(); using var json = JsonDocument.Parse(payload);
            Assert.Equal(stringJob ? "foo" : command.GetType().FullName, json.RootElement.GetProperty("displayName").GetString());
            if (stringJob) Assert.Equal("data", json.RootElement.GetProperty("data")[0].GetString());
            if (serialized)
            {
                observations.Add(["isArray", body is JsonObject]); observations.Add(["canonical", body.AsObject().Select(pair => pair.Key).Order(StringComparer.Ordinal).ToArray()]);
                observations.Add(["equals", body["QueueUrl"]!.GetValue<string>()]); observations.Add(["equals", body["MessageGroupId"]!.GetValue<string>()]); observations.Add(["equals", body["MessageDeduplicationId"]!.GetValue<string>()]);
                var restored = Assert.IsType<DedupCommand>(Codec().Decode(json.RootElement.GetProperty("data").GetProperty("command").GetString()!).Restore());
                observations.Add(["instanceOf", "FakeSqsJobWithDeduplication"]); Assert.IsAssignableFrom<Delegate>(restored.Deduplicator); observations.Add(["instanceOf", "SerializableClosure"]);
                Assert.Equal("deduplication-id-1", transport.GetQueueableOptions(restored, queueName, payload)["MessageDeduplicationId"]); observations.Add(["notFalse", true]);
            }
            else { observations.Add(["true", true]); body.AsObject().Remove("MessageBody"); observations.Add(["equals", body]); }
        };
        handler.Replies.Enqueue(JsonSerializer.Serialize(new { MessageId = messageId }));
        var delayed = source.StartsWith("testDelayed", StringComparison.Ordinal); object? id;
        if (pending || serialized)
        {
            using var dispatch = scope.ServiceProvider.GetRequiredService<BusDispatcher>().Pending(command); if (delayed) dispatch.WithDelay(10); id = null;
        }
        else if (stringJob) id = delayed ? transport.Later(source.Contains("DateTime", StringComparison.Ordinal) ? (object)new Clock().GetUtcNow().AddSeconds(5) : 10, "foo", new[] { "data" }, queueName) : transport.Push("foo", new[] { "data" }, queueName);
        else id = delayed ? transport.LaterCommand(10, command, queueName) : transport.PushCommand(command, queueName);
        if (!pending && !serialized) observations.Add(["equals", id]);
        if (source.Contains("EmptyMessageGroup", StringComparison.Ordinal)) { Assert.Equal(1, ((GroupCommand)command).Calls); observations.Add(["same", ((GroupCommand)command).Calls]); }
        if (source == "testPushProperlyPushesJobObjectOntoSqsFifoQueueWithDeduplicationId")
        {
            var call = Assert.Single(((DedupCommand)command).Calls); observations.Add(["count", 1]); using var payload = JsonDocument.Parse(call.Payload); Assert.Equal(typeof(DedupCommand).FullName, payload.RootElement.GetProperty("displayName").GetString()); observations.Add(["true", true]); observations.Add(["same", call.Queue]);
        }
        Assert.Single(handler.Requests); Assert.Empty(handler.Replies); observations.Add(["same", handler.Replies.Count]);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(observations)), source + "\n" + JsonSerializer.Serialize(observations));
    }
    public class Command : Queueable, IShouldQueue { public void Handle() { } }
    public sealed class GroupCommand : Command
    {
        public bool Empty { get; set; }
        public bool ThrowOnCall { get; set; }
        [JsonIgnore] public int Calls { get; private set; }
        public new string MessageGroup() { Calls++; Assert.False(ThrowOnCall); return Empty ? "" : "group-1"; }
    }
    public sealed class DedupCommand : Command
    {
        public bool ThrowOnCall { get; set; }
        [JsonIgnore] public List<(string Payload, string? Queue)> Calls { get; } = [];
        public string DeduplicationId(string payload, string? queue) { Assert.False(ThrowOnCall); Calls.Add((payload, queue)); return "deduplication-id-1"; }
    }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); }
}
