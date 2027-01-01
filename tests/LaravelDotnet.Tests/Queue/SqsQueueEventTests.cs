using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Amazon.SQS;
using Amazon.SQS.Model;
using LaravelDotnet.Bus;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class SqsQueueEventTests
{
    internal static bool IsReferenceCase(string source) => source is "testBulkSendsAllJobsInASingleBatchRequest" or "testBulkRaisesQueueingAndQueuedEventsForEachJob" or "testBulkNormalizesEnumQueueNameInEvents" or "testBulkComputesQueueableOptionsBeforeApplyingOverflow" or "testBulkFiresQueuedEventsForSuccessfulChunksWhenAnotherChunkFails";
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqs-queue.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (IsReferenceCase(row.GetProperty("source").GetString()!)) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalBulkEventAndPayloadAssertionsReplay(string source, string expected)
    {
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler); var observed = new List<object?[]>(); var events = new EventDispatcher(); var queueing = new List<JobQueueing>(); var queued = new List<JobQueued>(); var queueNames = new List<string?>();
        events.Listen<JobQueueing>(value => { queueing.Add(value); queueNames.Add(value.Queue); }); events.Listen<JobQueued>(value => { queued.Add(value); queueNames.Add(value.Queue); });
        using var services = new ServiceCollection().AddLaravelCache().AddLaravelBus().BuildServiceProvider();
        var overflow = source == "testBulkComputesQueueableOptionsBeforeApplyingOverflow"; var partial = source == "testBulkFiresQueuedEventsForSuccessfulChunksWhenAnotherChunkFails"; var first = source == "testBulkSendsAllJobsInASingleBatchRequest";
        using var malformedResultClient = first ? new MalformedResultClient(() => { observed.Add(["same", "SendMessageBatch"]); observed.Add(["notFalse", true]); }) : null;
        var queueName = overflow ? "emails.fifo" : "emails"; var queue = new SqsQueue(malformedResultClient ?? client, queueName, "https://sqs.someregion.amazonaws.com/1234567891011/", services: services, codec: SqsQueueSubmissionTests.Codec(), events: events, overflow: new SqsOverflowOptions { Enabled = overflow, Always = overflow }) { ConnectionName = "sqs" };
        services.GetRequiredService<QueueDeduplicatorRegistry>().Register("payload-prefix", (_, _, payload, _) => "dedupe-" + payload);
        var failure = new InvalidOperationException("chunk failed");
        handler.Observe = (operation, _) => { observed.Add(["same", operation]); if (first || overflow) observed.Add(["notFalse", true]); if (partial && handler.Requests.Count == 2) throw failure; };
        handler.ReplyFactory = (_, body) =>
        {
            if (overflow) return "{\"Successful\":[],\"Failed\":[]}";
            var successful = body["Entries"]!.AsArray().Select((entry, index) => new { Id = first ? "placeholder" : entry!["Id"]!.GetValue<string>(), MessageId = "mid-" + index, MD5OfMessageBody = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(entry!["MessageBody"]!.GetValue<string>()))) }).ToArray();
            return JsonSerializer.Serialize(new { Successful = first ? successful.Take(1).ToArray() : successful, Failed = Array.Empty<object>() });
        };
        switch (source)
        {
            case "testBulkSendsAllJobsInASingleBatchRequest":
                queue.Bulk(["a", "b", "c"], "data", "emails"); var captured = Assert.Single(malformedResultClient!.Requests); observed.Add(["same", captured.QueueUrl]); observed.Add(["count", captured.Entries.Count]);
                observed.Add(["same", captured.Entries.Select(entry => JsonNode.Parse(entry.MessageBody)!["job"]!.GetValue<string>()).ToArray()]); Assert.Equal(["0", "1", "2"], captured.Entries.Select(entry => entry.Id)); Assert.Empty(queued); Assert.Empty(handler.Requests); break;
            case "testBulkRaisesQueueingAndQueuedEventsForEachJob":
                queue.Bulk(["a", "b"], "data", "emails"); observed.Add(["count", queueing.Count]); observed.Add(["count", queued.Count]); observed.Add(["same", queued.Select(value => value.Id).ToArray()]); Assert.Equal(4, queueNames.Count); break;
            case "testBulkNormalizesEnumQueueNameInEvents":
                queue.Bulk(["a"], "data", QueueName.Emails); observed.Add(["same", queueNames]); break;
            case "testBulkComputesQueueableOptionsBeforeApplyingOverflow":
                var command = new SqsQueueSubmissionTests.Command(); command.OnGroup("group-1").WithDeduplicator(QueueDeduplicators.Named("payload-prefix")); queue.BulkCommands([command], queueName);
                var entry = Assert.Single(handler.Requests).Body["Entries"]![0]!; var pointerBody = entry["MessageBody"]!.GetValue<string>(); using (var pointer = JsonDocument.Parse(pointerBody))
                {
                    var stored = Assert.IsType<string>(services.GetRequiredService<CacheStoreRegistry>().Store().Get(pointer.RootElement.GetProperty("@pointer").GetString()!)); using var raw = JsonDocument.Parse(stored);
                    Assert.Equal(typeof(SqsQueueSubmissionTests.Command).FullName, raw.RootElement.GetProperty("displayName").GetString()); observed.Add(["true", true]); Assert.Equal("dedupe-" + stored, entry["MessageDeduplicationId"]!.GetValue<string>()); observed.Add(["same", "dedupe-<original-payload>"]);
                }
                observed.Add(["same", entry["MessageGroupId"]!.GetValue<string>()]); const string prefix = "{\"@pointer\":\"laravel:sqs-payloads:"; Assert.StartsWith(prefix, pointerBody); observed.Add(["startsWith", prefix]); break;
            case "testBulkFiresQueuedEventsForSuccessfulChunksWhenAnotherChunkFails":
                Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => queue.Bulk(Enumerable.Range(1, 15).Select(value => value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(), "data", "emails")));
                observed.Add(["same", failure.Message]); observed.Add(["count", queued.Count]); Assert.Equal(25, queueing.Count + queued.Count); Assert.Equal(2, handler.Requests.Count); break;
        }
        observed.Add(["same", handler.Replies.Count]); Assert.Empty(handler.Replies);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(observed)), source + "\n" + JsonSerializer.Serialize(observed));
    }
    private enum QueueName { [JsonStringEnumMemberName("emails")] Emails }
    // The original PHP SDK fixture returns an unknown success Id. The .NET SDK rejects that
    // malformed service response before the driver sees it, so preserve it at the SDK boundary.
    private sealed class MalformedResultClient(Action observed) : AmazonSQSClient("foo", "bar", new AmazonSQSConfig { ServiceURL = "http://sqs.invalid", AuthenticationRegion = "us-east-1" })
    {
        public List<SendMessageBatchRequest> Requests { get; } = [];
        public override Task<SendMessageBatchResponse> SendMessageBatchAsync(SendMessageBatchRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested(); Requests.Add(request); observed();
            return Task.FromResult(new SendMessageBatchResponse { Successful = [new SendMessageBatchResultEntry { Id = "placeholder", MessageId = "mid-1" }], Failed = [] });
        }
    }
}
