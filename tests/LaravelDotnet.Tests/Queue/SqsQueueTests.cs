using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Amazon.Runtime;
using Amazon.SQS;
using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class SqsQueueTests
{
    private const string Prefix = "https://sqs.someregion.amazonaws.com/1234567891011/";
    private const string MessageId = "e3cd03ee-59a3-4ad8-b0aa-ee2e3808ac81";
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqs-queue.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            if (!SqsQueueBatchTests.IsReferenceCase(row.GetProperty("source").GetString()!) && !SqsQueueFailureTests.IsReferenceCase(row.GetProperty("source").GetString()!) && !SqsQueueTransactionTests.IsReferenceCase(row.GetProperty("source").GetString()!) && !SqsQueueOverflowTests.IsReferenceCase(row.GetProperty("source").GetString()!) && !SqsQueueSubmissionTests.IsReferenceCase(row.GetProperty("source").GetString()!) && !SqsQueueEventTests.IsReferenceCase(row.GetProperty("source").GetString()!)) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalSqsAssertionsReplayThroughActualSdkRequests(string source, string expected)
    {
        var observations = new List<object?[]>(); using var handler = new ScriptedHandler(); using var client = Client(handler);
        handler.Observe = (operation, body) =>
        {
            observations.Add(["same", operation]);
            if (operation == "ReceiveMessage")
            {
                Assert.False(body.AsObject().ContainsKey("AttributeNames"));
                Assert.Equal("ApproximateReceiveCount", Assert.Single(body["MessageSystemAttributeNames"]!.AsArray())!.GetValue<string>());
                body["AttributeNames"] = body["MessageSystemAttributeNames"]!.DeepClone(); body.AsObject().Remove("MessageSystemAttributeNames");
            }
            if (source != "testPopPassesOverflowStorageOptionsToJob") observations.Add(["equals", body]);
        };
        var queue = new SqsQueue(client, "emails", Prefix);
        switch (source)
        {
            case "testPopProperlyPopsJobOffOfSqs":
            case "testPopProperlyHandlesEmptyMessage":
            case "testPopPassesOverflowStorageOptionsToJob":
                if (source == "testPopPassesOverflowStorageOptionsToJob") queue = new SqsQueue(client, "emails", Prefix, overflow: new SqsOverflowOptions { Enabled = true, Store = "database", DeleteAfterProcessing = true });
                const string receivedBody = "{\"job\":\"foo\",\"data\":[\"data\"]}";
                handler.Replies.Enqueue(source == "testPopProperlyHandlesEmptyMessage" ? "{\"Messages\":null}" : JsonSerializer.Serialize(new { Messages = new[] { new { Body = receivedBody, MD5OfBody = Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(receivedBody))), ReceiptHandle = "receipt", MessageId } } }));
                var job = queue.Pop("emails");
                if (source == "testPopProperlyHandlesEmptyMessage") { Assert.Null(job); observations.Add(["null", null]); }
                else { Assert.IsType<SqsJob>(job); observations.Add(["instanceOf", nameof(SqsJob)]); }
                break;
            case "testSizeProperlyReadsSqsQueueSize":
                handler.Replies.Enqueue(JsonSerializer.Serialize(new { Attributes = new { ApproximateNumberOfMessages = "1", ApproximateNumberOfMessagesDelayed = "2", ApproximateNumberOfMessagesNotVisible = "3" } }));
                observations.Add(["equals", queue.Size("emails")]); break;
            case "testPendingSizeProperlyReadsSqsQueuePendingSize":
            case "testDelayedSizeProperlyReadsSqsQueueDelayedSize":
            case "testReservedSizeProperlyReadsSqsQueueReservedSize":
                var attribute = source.Contains("Pending", StringComparison.Ordinal) ? "ApproximateNumberOfMessages" : source.Contains("Delayed", StringComparison.Ordinal) ? "ApproximateNumberOfMessagesDelayed" : "ApproximateNumberOfMessagesNotVisible";
                handler.Replies.Enqueue(JsonSerializer.Serialize(new { Attributes = new Dictionary<string, string> { [attribute] = attribute.EndsWith("Delayed", StringComparison.Ordinal) ? "2" : attribute.EndsWith("Visible", StringComparison.Ordinal) ? "3" : "1" } }));
                long Count() => source.Contains("Pending", StringComparison.Ordinal) ? queue.PendingSize("emails") : source.Contains("Delayed", StringComparison.Ordinal) ? queue.DelayedSize("emails") : queue.ReservedSize("emails");
                observations.Add(["equals", Count()]); handler.Replies.Enqueue("{\"Attributes\":{}}"); observations.Add(["equals", Count()]); break;
            case "testForwardedQueueNameIsUsedWhenPushing":
                var routes = new QueueRoutes().Forward("jobs", "processing", "sqs"); queue = new SqsQueue(client, "default", Prefix, routes: routes) { ConnectionName = "sqs" };
                handler.Replies.Enqueue(JsonSerializer.Serialize(new { MessageId })); queue.PushRaw("payload", "jobs"); break;
            case "testBulkDoesNothingWithEmptyInput": queue.Bulk([], "data", "emails"); break;
            default:
                Assert.StartsWith("testGet", source); var fifo = source.Contains("Fifo", StringComparison.Ordinal); var suffix = source.Contains("Suffix", StringComparison.Ordinal) || source.Contains("Suffixed", StringComparison.Ordinal) ? "-staging" : "";
                var once = source.Contains("Once", StringComparison.Ordinal); var noPrefix = source.Contains("WithoutPrefix", StringComparison.Ordinal);
                var defaultName = "emails" + (once ? suffix : "") + (fifo ? ".fifo" : ""); queue = new SqsQueue(client, noPrefix ? Prefix + defaultName : defaultName, noPrefix ? "" : Prefix, suffix);
                var first = queue.GetQueue(); observations.Add([fifo && suffix.Length > 0 ? "same" : "equals", first]);
                observations.Add(["equals", queue.GetQueue((noPrefix ? Prefix : "") + "test" + (once ? suffix : "") + (fifo ? ".fifo" : ""))]); break;
        }
        observations.Add(["same", handler.Replies.Count]); Assert.Empty(handler.Replies); if (handler.Requests.Count > 0) Assert.True(handler.Signed);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(observations)), source + "\n" + JsonSerializer.Serialize(observations));
    }

    internal static AmazonSQSClient Client(ScriptedHandler handler, AWSCredentials? credentials = null) => new(credentials ?? new BasicAWSCredentials("foo", "bar"), new AmazonSQSConfig { ServiceURL = "http://sqs.invalid", AuthenticationRegion = "us-east-1", MaxErrorRetry = 0, HttpClientFactory = new LocalHttpFactory(handler) });
    private sealed class LocalHttpFactory(HttpMessageHandler handler) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(handler, disposeHandler: false);
        public override bool UseSDKHttpClientCaching(IClientConfig clientConfig) => false;
        public override bool DisposeHttpClientsAfterUse(IClientConfig clientConfig) => true;
    }
    internal sealed class ScriptedHandler : HttpMessageHandler
    {
        public Queue<string> Replies { get; } = [];
        public List<(string Operation, JsonNode Body)> Requests { get; } = [];
        public Action<string, JsonNode>? Observe { get; set; }
        public Func<string, JsonNode, string>? ReplyFactory { get; set; }
        public Action<HttpRequestMessage>? InspectRequest { get; set; }
        public bool Signed { get; private set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested(); await Task.Yield(); Signed = request.Headers.Contains("Authorization");
            InspectRequest?.Invoke(request);
            var operation = request.Headers.GetValues("X-Amz-Target").Single().Split('.').Last(); var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            Requests.Add((operation, body.DeepClone())); Observe?.Invoke(operation, body);
            var response = new HttpResponseMessage(Status) { Content = new StringContent(ReplyFactory?.Invoke(operation, body) ?? Replies.Dequeue(), Encoding.UTF8, "application/x-amz-json-1.0"), RequestMessage = request };
            response.Headers.Add("x-amzn-RequestId", "local-test"); return response;
        }
    }
}
