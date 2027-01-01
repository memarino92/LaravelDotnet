namespace LaravelDotnet.Queue;

public sealed partial class RedisQueue
{
    public string GetQueue(object? queue) => GetQueue(QueueOption.Optional(queue));
    public string GetQueueRedisKey(object? queue) => GetQueueRedisKey(QueueOption.Optional(queue));
    public long Size(object? queue) => Size(QueueOption.Optional(queue));
    public long PendingSize(object? queue) => PendingSize(QueueOption.Optional(queue));
    public long DelayedSize(object? queue) => DelayedSize(QueueOption.Optional(queue));
    public long ReservedSize(object? queue) => ReservedSize(QueueOption.Optional(queue));
    public long? CreationTimeOfOldestPendingJob(object? queue) => CreationTimeOfOldestPendingJob(QueueOption.Optional(queue));
    public IReadOnlyList<InspectedJob> PendingJobs(object? queue) => PendingJobs(QueueOption.Optional(queue));
    public IReadOnlyList<InspectedJob> DelayedJobs(object? queue) => DelayedJobs(QueueOption.Optional(queue));
    public IReadOnlyList<InspectedJob> ReservedJobs(object? queue) => ReservedJobs(QueueOption.Optional(queue));
    public long Clear(object? queue) => Clear(QueueOption.Optional(queue));
    public RedisJob? Pop(object? queue, int index = 0) => Pop(QueueOption.Optional(queue), index);
    public string? PushRaw(string payload, object? queue) => PushRaw(payload, QueueOption.Optional(queue));
    public string? PushCommand(object command, object? queue) => PushCommand(command, QueueOption.Optional(queue));
    public string? LaterCommand(object delay, object command, object? queue) => LaterCommand(delay, command, QueueOption.Optional(queue));
    public void BulkCommands(IReadOnlyList<object> commands, object? queue) => BulkCommands(commands, QueueOption.Optional(queue));
}
