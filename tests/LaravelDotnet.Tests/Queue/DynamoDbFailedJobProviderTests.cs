using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using LaravelDotnet.Bus;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Queue.Failed;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class DynamoDbFailedJobProviderTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = Fixture(); foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalSdkAssertionsReplayThroughActualDotnetSdkRequests(string source, string expected)
    {
        using var handler = new ScriptedHandler(); using var client = Client(handler); var provider = new DynamoDbFailedJobProvider(client, "application", "table", new Clock()); var assertions = new List<object?[]>();
        var item = Item("uuid", "queue", "1767225600"); item["application"] = new { S = "application" }; item["expires_at"] = new { N = "1767225600" };
        switch (source)
        {
            case "testCanProperlyLogFailedJob":
                handler.Replies.Enqueue("{}"); var error = new Exception("Something went wrong."); Assert.Equal("00000000-0000-4000-8000-000000000001", provider.Log("connection", "queue", "{\"uuid\":\"00000000-0000-4000-8000-000000000001\"}", error));
                var body = handler.Requests.Single().Body; Assert.Equal(error.ToString(), body["Item"]!["exception"]!["S"]!.GetValue<string>()); body["Item"]!["exception"]!["S"] = "<exception>"; assertions.Add(["equals", body]); Assert.Equal("PutItem", handler.Requests.Single().Operation); break;
            case "testCanRetrieveAllFailedJobs": handler.Replies.Enqueue(JsonSerializer.Serialize(new { Items = new[] { item } })); assertions.Add(["equals", provider.All().Select(Shape).ToArray()]); assertions.Add(["equals", handler.Requests.Single().Body]); Assert.Equal("Query", handler.Requests.Single().Operation); break;
            case "testASingleJobCanBeFound": handler.Replies.Enqueue(JsonSerializer.Serialize(new { Item = item })); assertions.Add(["equals", Shape(provider.Find("id")!)]); assertions.Add(["equals", handler.Requests.Single().Body]); Assert.Equal("GetItem", handler.Requests.Single().Operation); break;
            case "testNullIsReturnedIfJobNotFound": handler.Replies.Enqueue("{}"); assertions.Add(["null", provider.Find("id") is null]); assertions.Add(["equals", handler.Requests.Single().Body]); break;
            case "testJobsCanBeDeleted": handler.Replies.Enqueue("{}"); Assert.True(provider.Forget("id")); assertions.Add(["equals", handler.Requests.Single().Body]); Assert.Equal("DeleteItem", handler.Requests.Single().Operation); break;
            default: throw new InvalidOperationException(source);
        }
        Assert.Empty(handler.Replies); Assert.True(handler.Signed); AssertJson(expected, assertions);
    }
    [Fact]
    public async Task NativeSortingLooseQueueFiltersFirstPageAndCapabilitiesMatch()
    {
        using var fixture = Fixture(); var edge = fixture.RootElement.GetProperty("edges"); using var handler = new ScriptedHandler(); using var client = Client(handler); IFailedJobProvider storage = new DynamoDbFailedJobProvider(client, "application", "table"); var provider = (DynamoDbFailedJobProvider)storage;
        handler.Replies.Enqueue(JsonSerializer.Serialize(new { Items = edge.GetProperty("items"), LastEvaluatedKey = new { uuid = new { S = "cursor" } } }));
        AssertJson(edge.GetProperty("ordered").GetRawText(), (await provider.AllAsync()).Select(Shape).ToArray()); Assert.Single(handler.Requests);
        handler.Replies.Enqueue(JsonSerializer.Serialize(new { Items = edge.GetProperty("items") })); AssertJson(edge.GetProperty("ids").GetRawText(), await provider.IdsAsync("1"));
        Assert.Equal(edge.GetProperty("flushMessage").GetString(), Assert.Throws<NotSupportedException>(() => provider.Flush()).Message);
        Assert.Equal(edge.GetProperty("countable").GetBoolean(), storage is ICountableFailedJobProvider); Assert.Equal(edge.GetProperty("prunable").GetBoolean(), storage is IPrunableFailedJobProvider);
        Assert.Throws<NotSupportedException>(() => provider.Count()); Assert.Throws<NotSupportedException>(() => provider.Prune(DateTimeOffset.UtcNow)); Assert.Equal(2, handler.Requests.Count);
    }
    [Fact]
    public async Task SdkErrorsPropagateAndCancellationDoesNotSendARequest()
    {
        using var handler = new ScriptedHandler { Status = HttpStatusCode.BadRequest }; using var client = Client(handler); var provider = new DynamoDbFailedJobProvider(client, "application", "table");
        var reply = "{\"__type\":\"com.amazonaws.dynamodb.v20120810#ProvisionedThroughputExceededException\",\"message\":\"capacity\"}";
        handler.Replies.Enqueue(reply); var error = await Assert.ThrowsAsync<ProvisionedThroughputExceededException>(() => provider.ForgetAsync("id")); Assert.Contains("capacity", error.Message);
        handler.Replies.Enqueue(reply); Assert.Throws<ProvisionedThroughputExceededException>(() => provider.Forget("id")); Assert.Equal(2, handler.Requests.Count);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.AllAsync(cancellation.Token)); Assert.Equal(2, handler.Requests.Count);
    }
    [Fact]
    public void SynchronousFacadeRestoresTheCallerSynchronizationContext()
    {
        using var handler = new ScriptedHandler(); using var client = Client(handler); var provider = new DynamoDbFailedJobProvider(client, "application", "table"); handler.Replies.Enqueue("{}"); var previous = SynchronizationContext.Current; var context = new RejectingContext();
        try { SynchronizationContext.SetSynchronizationContext(context); Assert.True(provider.Forget("id")); Assert.Same(context, SynchronizationContext.Current); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
    [Fact]
    public void RegisteredProviderStoresFailureThroughTheSharedQueueListener()
    {
        using var handler = new ScriptedHandler(); using var client = Client(handler); var provider = new DynamoDbFailedJobProvider(client, "application", "table", new Clock()); handler.Replies.Enqueue("{}");
        using var root = new ServiceCollection().AddLaravelSyncQueue().AddLaravelFailedJobs(_ => provider).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); string? observed = null;
        scope.ServiceProvider.GetRequiredService<EventDispatcher>().Listen<JobFailed>(failure => observed = failure.Exception.ToString());
        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(new FailingCommand())); var body = handler.Requests.Single().Body;
        Assert.Equal("PutItem", handler.Requests.Single().Operation); Assert.Equal(observed, body["Item"]!["exception"]!["S"]!.GetValue<string>()); Assert.Equal("sync", body["Item"]!["queue"]!["S"]!.GetValue<string>());
    }
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "dynamodb-failed-jobs.json")));
    private static Dictionary<string, object> Item(string id, string queue, string timestamp) => new() { ["uuid"] = new { S = id }, ["connection"] = new { S = "connection" }, ["queue"] = new { S = queue }, ["payload"] = new { S = "payload" }, ["exception"] = new { S = "exception" }, ["failed_at"] = new { N = timestamp } };
    private static object Shape(FailedJob job) => new { id = job.Id, connection = job.Connection, queue = job.Queue, payload = job.Payload, exception = job.Exception, failed_at = job.FailedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "+0000" };
    private static void AssertJson(string expected, object value) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(value)), expected + "\n" + JsonSerializer.Serialize(value));
    private static AmazonDynamoDBClient Client(ScriptedHandler handler) => new(new BasicAWSCredentials("foo", "bar"), new AmazonDynamoDBConfig { ServiceURL = "http://dynamodb.invalid", AuthenticationRegion = "us-east-1", EndpointDiscoveryEnabled = false, MaxErrorRetry = 0, HttpClientFactory = new LocalHttpFactory(handler) });
    private sealed class LocalHttpFactory(HttpMessageHandler handler) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(handler, disposeHandler: false);
        public override bool UseSDKHttpClientCaching(IClientConfig clientConfig) => false;
        public override bool DisposeHttpClientsAfterUse(IClientConfig clientConfig) => true;
    }
    private sealed class ScriptedHandler : HttpMessageHandler
    {
        public Queue<string> Replies { get; } = []; public List<(string Operation, JsonNode Body)> Requests { get; } = []; public HttpStatusCode Status = HttpStatusCode.OK; public bool Signed;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested(); await Task.Yield();
            Signed = request.Headers.Contains("Authorization"); Requests.Add((request.Headers.GetValues("X-Amz-Target").Single().Split('.').Last(), JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!));
            var response = new HttpResponseMessage(Status) { Content = new StringContent(Replies.Dequeue(), Encoding.UTF8, "application/x-amz-json-1.0"), RequestMessage = request }; response.Headers.Add("x-amzn-RequestId", "local-test"); return response;
        }
    }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); }
    private sealed class RejectingContext : SynchronizationContext { public override void Post(SendOrPostCallback callback, object? state) => throw new InvalidOperationException("Unexpected caller context capture."); }
    public sealed class FailingCommand : Queueable, IShouldQueue { public void Handle() => throw new InvalidOperationException("DynamoDB failure"); }
}
