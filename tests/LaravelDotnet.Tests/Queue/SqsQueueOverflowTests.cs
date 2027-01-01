using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class SqsQueueOverflowTests
{
    internal static bool IsReferenceCase(string source) => source.StartsWith("testPushRaw", StringComparison.Ordinal) || source.StartsWith("testClear", StringComparison.Ordinal);
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqs-queue.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (IsReferenceCase(row.GetProperty("source").GetString()!)) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalOverflowAndPurgeAssertionsReplay(string source, string expected)
    {
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler); var observed = new List<object?[]>();
        var raw = source.StartsWith("testPushRaw", StringComparison.Ordinal); var offload = source is "testPushRawStoresPayloadToCacheWhenExceedingThreshold" or "testPushRawAlwaysStoresToCacheWhenAlwaysIsTrue";
        var flush = source is "testClearFlushesOverflowStoreWhenFlushOnClearEnabled" or "testClearForwardsConfiguredStoreNameToFactory";
        var target = new CacheRepository(new ArrayCacheStore()); target.Put("foo", "bar"); var other = new CacheRepository(new ArrayCacheStore()); other.Put("other", "retained");
        var name = source == "testClearForwardsConfiguredStoreNameToFactory" ? "redis" : "database"; var registry = new CacheStoreRegistry(other).Register(name, target); var resolutions = 0;
        using var services = new ServiceCollection().AddSingleton<CacheStoreRegistry>(_ => { Assert.True(offload || flush, "An inactive overflow policy resolved cache services."); resolutions++; return registry; }).BuildServiceProvider();
        var options = new SqsOverflowOptions { Enabled = source is not ("testPushRawDoesNotStoreToCacheWhenNotEnabled" or "testClearDoesNotFlushOverflowStoreWhenOverflowDisabled"), Store = name, Always = source == "testPushRawAlwaysStoresToCacheWhenAlwaysIsTrue", DeleteAfterProcessing = true, FlushOnClear = source != "testClearDoesNotFlushOverflowStoreWhenFlushOnClearDisabled" };
        var queue = new SqsQueue(client, "emails", "https://sqs.someregion.amazonaws.com/1234567891011/", services: services, overflow: options);
        if (raw)
        {
            var uuid = source == "testPushRawStoresPayloadToCacheWhenExceedingThreshold" ? "test-uuid-1234" : source == "testPushRawAlwaysStoresToCacheWhenAlwaysIsTrue" ? "test-uuid-always" : "test-uuid";
            var large = source is "testPushRawStoresPayloadToCacheWhenExceedingThreshold" or "testPushRawDoesNotStoreToCacheWhenNotEnabled";
            var payload = JsonSerializer.Serialize(new { uuid, job = "App\\Jobs\\TestJob", data = large ? new string('x', SqsQueue.MaxPayloadSize) : "small" });
            var pointer = SqsQueue.ExtendedPayloadCachePrefix + uuid;
            handler.Observe = (operation, body) =>
            {
                Assert.Equal("SendMessage", operation); observed.Add(["same", operation]);
                Assert.Equal(offload ? JsonSerializer.Serialize(new Dictionary<string, string> { ["@pointer"] = pointer }) : payload, body["MessageBody"]!.GetValue<string>()); observed.Add(["notFalse", true]);
            };
            handler.Replies.Enqueue("{\"MessageId\":\"sent-id\"}"); queue.PushRaw(payload, "emails");
            if (offload) Assert.Equal(payload, target.Get(pointer)); else Assert.Null(target.Get(pointer));
        }
        else
        {
            handler.Observe = (operation, body) => { observed.Add(["same", operation]); observed.Add(["equals", body]); };
            handler.Replies.Enqueue("{\"Attributes\":{\"ApproximateNumberOfMessages\":\"3\",\"ApproximateNumberOfMessagesDelayed\":\"1\",\"ApproximateNumberOfMessagesNotVisible\":\"1\"}}"); handler.Replies.Enqueue("{}");
            observed.Add(["same", queue.Clear("emails")]);
            if (flush) { Assert.Null(target.Get("foo")); observed.Add(["null", null]); } else Assert.Equal("bar", target.Get("foo"));
        }
        Assert.Equal(offload || flush ? 1 : 0, resolutions); Assert.Equal("retained", other.Get("other")); Assert.Empty(handler.Replies); observed.Add(["same", handler.Replies.Count]);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(observed)), source + "\n" + JsonSerializer.Serialize(observed));
    }
}
