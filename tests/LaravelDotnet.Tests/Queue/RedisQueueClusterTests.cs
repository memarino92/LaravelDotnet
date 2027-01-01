using System.Text.Json;
using LaravelDotnet.Queue;
using StackExchange.Redis;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class RedisQueueClusterTests : IDisposable
{
    private readonly ConnectionMultiplexer connection;
    private readonly string prefix = "cluster:" + Guid.NewGuid().ToString("N") + ":";
    public RedisQueueClusterTests()
    {
        var endpoints = Environment.GetEnvironmentVariable("LARAVELDOTNET_REDIS_CLUSTER_ENDPOINTS") ?? throw new InvalidOperationException("Use tools/test-redis-queue.ps1 to start the owned physical cluster.");
        connection = ConnectionMultiplexer.Connect(endpoints + ",abortConnect=true,connectTimeout=5000,syncTimeout=5000");
    }
    private static string Payload(string id) => JsonSerializer.Serialize(new { id, attempts = 0, createdAt = 1767225600, job = "handler", data = "" });

    [Fact]
    public void RealClusterReservesReleasesMigratesInspectsAndClearsAcrossEveryPrimary()
    {
        var queue = new RedisQueue(connection, new() { Prefix = prefix }); Assert.True(queue.IsClusterConnection);
        var primaries = new HashSet<string>(); var names = Enumerable.Range(0, 32).Select(index => "queue-" + index).ToArray();
        foreach (var name in names)
        {
            var key = queue.GetQueueRedisKey(name); primaries.Add(connection.GetServer((RedisKey)key).EndPoint.ToString()!);
            queue.PushRaw(Payload(name), name); Assert.Single(queue.PendingJobs(name)); var job = Assert.IsType<RedisJob>(queue.Pop(name));
            Assert.Equal(name, job.Id); job.Release(-1); var retry = Assert.IsType<RedisJob>(queue.Pop(name)); Assert.Equal(2, retry.Attempts); retry.Delete();
            queue.PushRaw(Payload(name + "-next"), name); queue.LaterRaw(100, Payload(name + "-later"), name);
        }
        Assert.Equal(3, primaries.Count); Assert.Equal(names.OrderBy(value => value, StringComparer.Ordinal), queue.AllQueueNames().OrderBy(value => value, StringComparer.Ordinal));
        Assert.Equal(64, queue.TotalSize()); Assert.Equal(32, queue.TotalPendingSize()); Assert.Equal(32, queue.TotalDelayedSize()); Assert.Equal(0, queue.TotalReservedSize());
        foreach (var name in names) Assert.Equal(2, queue.Clear(name)); Assert.Equal(0, queue.TotalSize());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("foo{}{bar}")]
    [InlineData("foo{bar")]
    [InlineData("foo}bar")]
    [InlineData("{existing}")]
    public void NativeBracePoliciesKeepAllLuaKeysInOnePhysicalSlot(string name)
    {
        var queue = new RedisQueue(connection, new() { Prefix = prefix }); var key = queue.GetQueueRedisKey(name);
        Assert.Equal(connection.GetHashSlot(key), connection.GetHashSlot(key + ":notify")); Assert.Equal(connection.GetHashSlot(key), connection.GetHashSlot(key + ":reserved")); Assert.Equal(connection.GetHashSlot(key), connection.GetHashSlot(key + ":delayed"));
        queue.PushRaw(Payload("braces"), name); var job = Assert.IsType<RedisJob>(queue.Pop(name)); job.Release(-1); queue.Pop(name)!.Delete(); Assert.Equal(0, queue.Clear(name));
    }

    [Fact]
    public void RealClusterBulkChunksProduceExactlyOneNotificationPerJob()
    {
        var queue = new RedisQueue(connection, new() { Prefix = prefix }, new RegisteredQueueCommandCodec().RegisterJson<RedisQueueTests.Command>("command"));
        queue.BulkCommands(Enumerable.Range(0, 1105).Select(index => (object)new RedisQueueTests.Command { Value = index }).ToArray());
        Assert.Equal(1105, queue.PendingSize()); Assert.Equal(1105, connection.GetDatabase().ListLength(queue.GetQueueRedisKey() + ":notify")); Assert.Equal(1105, queue.Clear());
    }
    [Fact]
    public async Task BlockingClusterPollingRoutesItsKeyAndCancelsTheOwnedConnection()
    {
        var endpoints = Environment.GetEnvironmentVariable("LARAVELDOTNET_REDIS_CLUSTER_ENDPOINTS")!;
        var queue = new RedisQueue(connection, new()
        {
            Prefix = prefix, BlockFor = 0,
            BlockingConnectionFactory = async () => await ConnectionMultiplexer.ConnectAsync(endpoints + ",abortConnect=true,connectTimeout=5000,asyncTimeout=2147483647,syncTimeout=2147483647")
        });
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var waiting = queue.PopAsync("cluster-wait", cancellationToken: cancellation.Token);
        try
        {
            await Task.Delay(150, cancellation.Token); queue.PushRaw(Payload("wake"), "cluster-wait");
            var job = await waiting.WaitAsync(TimeSpan.FromSeconds(5)); Assert.Equal("wake", job!.Id); job.Delete();
        }
        finally { cancellation.Cancel(); try { await waiting; } catch (OperationCanceledException) { } }
        using var cancelled = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queue.PopAsync("cluster-wait", cancellationToken: cancelled.Token).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(connection.IsConnected); Assert.Equal(0, queue.Size("cluster-wait"));
    }
    public void Dispose() { try { foreach (var server in connection.GetServers().Where(server => server.IsConnected && !server.IsReplica)) foreach (var key in server.Keys(pattern: prefix + "*")) connection.GetDatabase().KeyDelete(key); } finally { connection.Dispose(); } }
}
