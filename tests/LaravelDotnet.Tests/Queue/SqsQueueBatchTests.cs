using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class SqsQueueBatchTests
{
    internal static bool IsReferenceCase(string source) => source is "testBulkChunksAtTenMessagesPerBatch" or "testBulkChunksWhenCumulativePayloadSizeExceedsLimit" or "testBulkSendsFifoBatchesSequentiallyUsingTheQueueNameForMessageGroups" or "testBulkHonoursPerJobDelay" or "testBulkHonoursDelayAttribute";
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqs-queue.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (IsReferenceCase(row.GetProperty("source").GetString()!)) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalBatchBoundariesReplayThroughSdk(string source, string expected)
    {
        if (source is "testBulkHonoursPerJobDelay" or "testBulkHonoursDelayAttribute") { ReplayDelays(source, expected); return; }
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler); var observed = new List<object?[]>();
        handler.Observe = (operation, _) => { Assert.Equal("SendMessageBatch", operation); observed.Add(["same", operation]); observed.Add(["notFalse", true]); };
        handler.Replies.Enqueue("{\"Successful\":[],\"Failed\":[]}"); handler.Replies.Enqueue("{\"Successful\":[],\"Failed\":[]}");
        var fifo = source.Contains("Fifo", StringComparison.Ordinal); var queueName = fifo ? "emails.fifo" : "emails";
        var transport = new SqsQueue(client, queueName, "https://sqs.someregion.amazonaws.com/1234567891011/");
        if (source == "testBulkChunksWhenCumulativePayloadSizeExceedsLimit") transport.Bulk(["a", "b"], new string('x', (int)(SqsQueue.MaxPayloadSize * 0.6)), queueName);
        else transport.Bulk(Enumerable.Range(1, 15).Select(value => value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(), "data", queueName);
        observed.Add(["same", handler.Requests.Select(request => request.Body["Entries"]!.AsArray().Count).ToArray()]);
        if (fifo)
        {
            var first = handler.Requests[0].Body; observed.Add(["same", first["QueueUrl"]!.GetValue<string>()]); observed.Add(["same", first["Entries"]![0]!["MessageGroupId"]!.GetValue<string>()]);
            Assert.True(Guid.TryParse(first["Entries"]![0]!["MessageDeduplicationId"]!.GetValue<string>(), out _)); observed.Add(["notEmpty", true]);
        }
        observed.Add(["same", handler.Replies.Count]); Assert.Empty(handler.Replies); Assert.Equal(2, handler.Requests.Count);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(observed)), source + "\n" + JsonSerializer.Serialize(observed));
    }

    private static void ReplayDelays(string source, string expected)
    {
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler); var observed = new List<object?[]>();
        handler.Observe = (operation, _) => { observed.Add(["same", operation]); observed.Add(["notFalse", true]); }; handler.Replies.Enqueue("{\"Successful\":[],\"Failed\":[]}");
        var codec = new RegisteredQueueCommandCodec().RegisterJson<Command>("command").RegisterJson<AttributedCommand>("attribute");
        var queue = new SqsQueue(client, "emails", "https://sqs.someregion.amazonaws.com/1234567891011/", codec: codec);
        if (source == "testBulkHonoursPerJobDelay") queue.BulkCommands([new Command().WithDelay(30), new Command()], "emails");
        else queue.BulkCommands([new AttributedCommand(), new Command()], "emails");
        var entries = Assert.Single(handler.Requests).Body["Entries"]!.AsArray();
        var delay = entries[0]!["DelaySeconds"]!.GetValue<int>(); Assert.Equal(source == "testBulkHonoursPerJobDelay" ? 30 : 15, delay); observed.Add(["same", delay]);
        Assert.False(entries[1]!.AsObject().ContainsKey("DelaySeconds")); observed.Add(["arrayNotHasKey", "DelaySeconds"]); Assert.Empty(handler.Replies); observed.Add(["same", handler.Replies.Count]);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(observed)), source);
    }
    public class Command : Queueable, IShouldQueue { public void Handle() { } }
    [Delay(15)] public sealed class AttributedCommand : Command { }
}
