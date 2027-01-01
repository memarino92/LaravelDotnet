using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class RedisQueueReferenceTests
{
    public sealed record NativeCase(JsonElement Fixture) { public override string ToString() => Fixture.GetProperty("source").GetString()!; }
    public static IEnumerable<object[]> Cases()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "redis-queue.json")));
        return json.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("operations").GetArrayLength() > 0).Select(row => new object[] { new NativeCase(row.Clone()) }).ToArray();
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalKeyAndDiscoveryOperationsReplay(NativeCase reference)
    {
        var fixture = reference.Fixture; var calls = fixture.GetProperty("calls").EnumerateArray().ToArray(); var probes = 0;
        var cluster = calls.FirstOrDefault(call => call.GetProperty("kind").GetString() == "isCluster");
        var keys = new RedisQueueKeyspace(fixture.GetProperty("defaultQueue").GetString()!, "", () => { probes++; return cluster.ValueKind != JsonValueKind.Undefined && cluster.GetProperty("result").GetBoolean(); });
        foreach (var operation in fixture.GetProperty("operations").EnumerateArray())
        {
            object actual = operation.GetProperty("kind").GetString() switch
            {
                "queue" => keys.GetQueue(operation.GetProperty("argument").GetString()),
                "key" => keys.RedisKey(operation.GetProperty("argument").GetString()),
                "cluster" => keys.IsCluster,
                "names" => RedisQueueKeyspace.Names(calls.Where(call => call.GetProperty("kind").GetString() is "command" or "scan")
                    .SelectMany(call => call.GetProperty("kind").GetString() == "scan" ? call.GetProperty("result")[1].EnumerateArray() : call.GetProperty("result").EnumerateArray()).Select(value => value.GetString()!)),
                _ => throw new InvalidOperationException()
            };
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(operation.GetProperty("result").GetRawText()), JsonSerializer.SerializeToNode(actual)));
        }
        Assert.Equal(calls.Count(call => call.GetProperty("kind").GetString() == "isCluster"), probes);
    }
}
