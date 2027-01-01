using System.Text.Json;
using System.Text.Json.Nodes;
using Amazon.SQS.Model;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class SqsJobTests
{
    [Theory]
    [InlineData("{\"delay\":7}", 7L)]
    [InlineData("{\"backoff\":null,\"delay\":7}", 7L)]
    [InlineData("{\"backoff\":0,\"delay\":7}", 0L)]
    [InlineData("{\"backoff\":\"2,4\",\"delay\":7}", "2,4")]
    [InlineData("{}", null)]
    public void BackoffUsesNullCoalescingDelayFallback(string body, object? expected)
    {
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler);
        var queue = new SqsQueue(client, "emails");
        var job = new SqsJob(queue, new() { Body = body }, "emails", "sqs", null, new());
        Assert.Equal(expected, job.Backoff);
    }

    public static IEnumerable<object[]> Cases()
    {
        using var fixture = Fixture(); foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task OriginalJobLifecycleAssertionsReplayThroughSdk(string source, string expected)
    {
        using var fixture = Fixture(); var inputs = fixture.RootElement.GetProperty("inputs"); var url = inputs.GetProperty("queueUrl").GetString()!; var receipt = inputs.GetProperty("receiptHandle").GetString()!;
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler); var observations = new List<object?[]>();
        const string pointer = "laravel:sqs-payloads:some-uuid"; const string fullPayload = "{\"job\":\"foo\",\"data\":{\"key\":\"value\"}}";
        var pointerBody = JsonSerializer.Serialize(new Dictionary<string, string> { ["@pointer"] = pointer });
        var hasPointer = source is "testGetRawBodyResolvesPointerFromCache" or "testGetRawBodyReturnsPointerBodyWhenExtendedStoreIsDisabled" or "testGetRawBodyCachesResult" or "testDeleteCleansUpCacheKeyWhenCleanupEnabled" or "testDeleteDoesNotCleanUpWhenCleanupDisabled";
        var enabled = source is "testGetRawBodyResolvesPointerFromCache" or "testGetRawBodyCachesResult" or "testDeleteCleansUpCacheKeyWhenCleanupEnabled" or "testDeleteDoesNotCleanUpWhenCleanupDisabled" or "testDeleteDoesNotCleanUpWhenNoPointer";
        var cleanup = enabled && source != "testDeleteDoesNotCleanUpWhenCleanupDisabled";
        var needsCache = enabled && hasPointer && source != "testDeleteDoesNotCleanUpWhenCleanupDisabled";
        var target = new CacheRepository(new ArrayCacheStore()); target.Put(pointer, fullPayload); target.Put("unrelated", "retained");
        var registry = new CacheStoreRegistry(new CacheRepository(new ArrayCacheStore())).Register("database", target); var cacheResolutions = 0; var fired = new Handler();
        using var services = new ServiceCollection().AddSingleton(fired).AddSingleton(new QueueHandlerRegistry().Register<Handler>("foo"))
            .AddSingleton<CacheStoreRegistry>(_ => { Assert.True(needsCache); cacheResolutions++; return registry; }).BuildServiceProvider();
        var options = new SqsOverflowOptions { Enabled = enabled, Store = "database", DeleteAfterProcessing = cleanup };
        var queue = new SqsQueue(client, "emails", services: services, overflow: options);
        var message = new Message { Body = hasPointer ? pointerBody : inputs.GetProperty("payload").GetString(), MessageId = inputs.GetProperty("messageId").GetString(), ReceiptHandle = receipt, Attributes = new Dictionary<string, string> { ["ApproximateReceiveCount"] = "1" } };
        var job = new SqsJob(queue, message, url, "connection-name", null, options);
        switch (source)
        {
            case "testFireProperlyCallsTheJobHandler":
                await job.FireAsync(services); var call = Assert.Single(fired.Fired); Assert.Same(job, call.Job); Assert.Equal("data", Assert.Single(Assert.IsType<object?[]>(call.Data)));
                observations.Add(["same", new object?[][] { [new { sqsJob = true }, call.Data] }]); break;
            case "testDeleteRemovesTheJobFromSqs":
                handler.Replies.Enqueue("{}"); job.Delete(); Assert.True(job.IsDeleted); RecordReceipt("DeleteMessage"); break;
            case "testReleaseProperlyReleasesTheJobOntoSqs":
                handler.Replies.Enqueue("{}"); job.Release(0); Assert.True(job.IsReleased); observations.Add(["true", true]); RecordReceipt("ChangeMessageVisibility"); observations.Add(["same", handler.Requests.Single().Body["VisibilityTimeout"]!.GetValue<int>()]); break;
            case "testGetRawBodyResolvesPointerFromCache": observations.Add(["equals", job.RawBody]); break;
            case "testGetRawBodyReturnsNormalBodyWithoutPointer": observations.Add(["equals", job.RawBody]); break;
            case "testGetRawBodyReturnsPointerBodyWhenExtendedStoreIsDisabled": observations.Add(["equals", job.RawBody]); break;
            case "testGetRawBodyCachesResult": Assert.Equal(fullPayload, job.RawBody); target.Put(pointer, "changed-after-first-read"); observations.Add(["equals", job.RawBody]); break;
            case "testDeleteCleansUpCacheKeyWhenCleanupEnabled": handler.Replies.Enqueue("{}"); job.Delete(); Assert.Null(target.Get(pointer)); Assert.Equal("DeleteMessage", Assert.Single(handler.Requests).Operation); break;
            case "testDeleteDoesNotCleanUpWhenCleanupDisabled":
            case "testDeleteDoesNotCleanUpWhenNoPointer": handler.Replies.Enqueue("{}"); job.Delete(); Assert.Equal(fullPayload, target.Get(pointer)); Assert.Equal("DeleteMessage", Assert.Single(handler.Requests).Operation); break;
            default: throw new InvalidOperationException(source);
        }
        Assert.Equal(needsCache ? 1 : 0, cacheResolutions); Assert.Equal("retained", target.Get("unrelated")); Assert.Same(client, job.GetSqs()); Assert.Same(message, job.GetSqsJob()); Assert.Equal(inputs.GetProperty("messageId").GetString(), job.Id); Assert.Equal(1, job.Attempts); Assert.Equal(url, job.Queue); Assert.Equal("connection-name", job.ConnectionName); Assert.Empty(handler.Replies);
        if (handler.Requests.Count > 0) Assert.True(handler.Signed);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(observations)), source + "\n" + JsonSerializer.Serialize(observations));
        void RecordReceipt(string operation)
        {
            var request = Assert.Single(handler.Requests); Assert.Equal(operation, request.Operation); observations.Add(["same", request.Operation]); observations.Add(["same", request.Body["QueueUrl"]!.GetValue<string>()]); observations.Add(["same", request.Body["ReceiptHandle"]!.GetValue<string>()]);
        }
    }
    [Fact]
    public void InactivePointersNeverResolveCacheAndNormalBodiesAreNotCached()
    {
        using var fixture = Fixture(); using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler);
        using var services = new ServiceCollection().AddSingleton<CacheStoreRegistry>(_ => throw new InvalidOperationException("An inactive pointer accessed cache.")).BuildServiceProvider();
        var options = new SqsOverflowOptions { Enabled = true, DeleteAfterProcessing = true }; var transport = new SqsQueue(client, "queue", services: services, overflow: options);
        foreach (var row in fixture.RootElement.GetProperty("pointerEdges").EnumerateArray())
        {
            var body = row.GetProperty("body").GetString()!; var message = new Message { Body = body, MessageId = "id", ReceiptHandle = "receipt" }; var job = new SqsJob(transport, message, "https://sqs.us-east-1.amazonaws.com/123/queue", "sqs", null, options);
            Assert.Equal(body, job.RawBody); handler.Replies.Enqueue("{}"); job.Delete(); Assert.True(job.IsDeleted);
        }
        var reads = fixture.RootElement.GetProperty("normalReads"); var normal = new Message { Body = reads[0].GetString() }; var current = new SqsJob(transport, normal, "queue", "sqs", null, options);
        Assert.Equal(reads[0].GetString(), current.RawBody); normal.Body = reads[1].GetString(); Assert.Equal(reads[1].GetString(), current.RawBody);
        Assert.Equal(fixture.RootElement.GetProperty("pointerEdges").GetArrayLength(), handler.Requests.Count); Assert.Empty(handler.Replies);
    }
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqs-jobs.json")));
    [Fact]
    public async Task FailedAcknowledgmentPreservesTheOffloadedPayload()
    {
        using var handler = new SqsQueueTests.ScriptedHandler { Status = System.Net.HttpStatusCode.BadRequest }; using var client = SqsQueueTests.Client(handler);
        const string pointer = "laravel:sqs-payloads:failed-ack"; var cache = new CacheRepository(new ArrayCacheStore()); cache.Put(pointer, "retained-payload");
        using var services = new ServiceCollection().AddSingleton(new CacheStoreRegistry(cache)).BuildServiceProvider(); var options = new SqsOverflowOptions { Enabled = true, DeleteAfterProcessing = true };
        var transport = new SqsQueue(client, "queue", services: services, overflow: options); var message = new Message { Body = JsonSerializer.Serialize(new Dictionary<string, string> { ["@pointer"] = pointer }), ReceiptHandle = "invalid-receipt", MessageId = "id" };
        var job = new SqsJob(transport, message, "https://sqs.us-east-1.amazonaws.com/123/queue", "sqs", null, options);
        handler.Replies.Enqueue("{\"__type\":\"com.amazonaws.sqs#ReceiptHandleIsInvalid\",\"message\":\"bad receipt\"}");
        var error = await Assert.ThrowsAnyAsync<Amazon.SQS.AmazonSQSException>(() => job.DeleteAsync()); Assert.Contains("bad receipt", error.Message);
        Assert.Equal("retained-payload", cache.Get(pointer)); Assert.Equal("DeleteMessage", Assert.Single(handler.Requests).Operation); Assert.True(job.IsDeleted); Assert.Empty(handler.Replies);
    }
    public sealed class Handler
    {
        public List<(QueueJob Job, object? Data)> Fired { get; } = [];
        public void Fire(QueueJob job, object? data) => Fired.Add((job, data));
    }
}
