using System.Text.Json;
using StackExchange.Redis;

namespace LaravelDotnet.Queue;

public sealed partial class RedisQueue
{
    public long Size(string? queue = null) { var key = GetQueueRedisKey(queue); return (long)database.ScriptEvaluate(RedisQueueLua.Size, [key, key + ":delayed", key + ":reserved"]); }
    public long PendingSize(string? queue = null) => database.ListLength(GetQueueRedisKey(queue));
    public long DelayedSize(string? queue = null) => database.SortedSetLength(GetQueueRedisKey(queue) + ":delayed");
    public long ReservedSize(string? queue = null) => database.SortedSetLength(GetQueueRedisKey(queue) + ":reserved");
    public IReadOnlyList<string> AllQueueNames() => RedisQueueKeyspace.Names(connection.GetEndPoints().Select(endpoint => connection.GetServer(endpoint))
        .Where(server => server.IsConnected && !server.IsReplica).SelectMany(server => server.Keys(database.Database, options.Prefix + "queues:*", pageSize: 1000)).Select(key => key.ToString()));
    public long TotalSize() => AllQueueNames().Sum(name => Size(name));
    public long TotalPendingSize() => AllQueueNames().Sum(name => PendingSize(name));
    public long TotalDelayedSize() => AllQueueNames().Sum(name => DelayedSize(name));
    public long TotalReservedSize() => AllQueueNames().Sum(name => ReservedSize(name));
    public long? CreationTimeOfOldestPendingJob(string? queue = null)
    {
        var payload = database.ListGetByIndex(GetQueueRedisKey(queue), 0); if (payload.IsNullOrEmpty) return null;
        try { using var json = JsonDocument.Parse(payload.ToString()); return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("createdAt", out var created) && created.ValueKind == JsonValueKind.Number ? created.GetInt64() : null; }
        catch (JsonException) { return null; }
    }
    public IReadOnlyList<InspectedJob> PendingJobs(string? queue = null) => database.ListRange(GetQueueRedisKey(queue)).Select(payload => InspectedJob.FromPayload(payload.ToString(), queue: RequestedQueue(queue))).ToArray();
    public IReadOnlyList<InspectedJob> DelayedJobs(string? queue = null) => database.SortedSetRangeByRank(GetQueueRedisKey(queue) + ":delayed").Select(payload => InspectedJob.FromPayload(payload.ToString(), queue: RequestedQueue(queue))).ToArray();
    public IReadOnlyList<InspectedJob> ReservedJobs(string? queue = null) => database.SortedSetRangeByRank(GetQueueRedisKey(queue) + ":reserved").Select(payload => InspectedJob.FromPayload(payload.ToString(), queue: RequestedQueue(queue))).ToArray();
    public IReadOnlyList<InspectedJob> AllPendingJobs() => AllQueueNames().SelectMany(name => PendingJobs(name)).ToArray();
    public IReadOnlyList<InspectedJob> AllDelayedJobs() => AllQueueNames().SelectMany(name => DelayedJobs(name)).ToArray();
    public IReadOnlyList<InspectedJob> AllReservedJobs() => AllQueueNames().SelectMany(name => ReservedJobs(name)).ToArray();
}
