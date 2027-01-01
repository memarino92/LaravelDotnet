using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class SqsQueueFailureTests
{
    internal static bool IsReferenceCase(string source) => source is "testBulkThrowsWhenSqsReportsFailedEntries" or "testBulkStopsSendingFifoBatchesAfterAFailedRequest" or "testBulkRethrowsTheOriginalExceptionWhenASingleBatchRequestFails";
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqs-queue.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (IsReferenceCase(row.GetProperty("source").GetString()!)) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalBatchFailureAssertionsReplay(string source, string expected)
    {
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler); var observed = new List<object?[]>();
        var original = new InvalidOperationException("SQS is down"); var rejected = source == "testBulkThrowsWhenSqsReportsFailedEntries";
        handler.Observe = (operation, _) => { Assert.Equal("SendMessageBatch", operation); observed.Add(["same", operation]); if (!rejected) throw original; };
        var fifo = source.Contains("Fifo", StringComparison.Ordinal); var name = fifo ? "emails.fifo" : "emails";
        var transport = new SqsQueue(client, name, "https://sqs.someregion.amazonaws.com/1234567891011/");
        if (rejected)
        {
            handler.Replies.Enqueue("{\"Successful\":[],\"Failed\":[{\"Id\":\"0\",\"Code\":\"InternalError\",\"Message\":\"oops\",\"SenderFault\":false}]}");
            var error = Assert.Throws<SqsBatchException>(() => transport.Bulk(["a"], "data", name));
            observed.Add(["same", error.Message]); observed.Add(["same", error.ErrorCode]); observed.Add(["same", error.ServiceMessage]); Assert.NotNull(error.Result); observed.Add(["notNull", true]);
            Assert.Equal(HttpStatusCode.OK, error.StatusCode); Assert.Equal("0", Assert.Single(error.Result.Failed).Id);
        }
        else
        {
            var commands = fifo ? Enumerable.Range(1, 15).Select(value => value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray() : ["a"];
            Assert.Same(original, Assert.Throws<InvalidOperationException>(() => transport.Bulk(commands, "data", name)));
            observed.Add(["exception", "RuntimeException", original.Message]);
        }
        Assert.Single(handler.Requests); Assert.Empty(handler.Replies); observed.Add(["same", handler.Replies.Count]);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(observed)), source + "\n" + JsonSerializer.Serialize(observed));
    }
}
