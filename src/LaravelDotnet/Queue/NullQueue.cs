namespace LaravelDotnet.Queue;

/// <summary>Discards submissions without capturing or executing their commands.</summary>
public sealed class NullQueue(TimeProvider? clock = null) : IQueue, IQueueConnection, IQueueConsumer, IQueueInspection, IRawQueue
{
    public string? ConnectionName { get; set; }
    public object? Push(object command, string? queue = null) => null;
    public object? Later(object delay, object command, string? queue = null) => null;
    public object? PushOn(string queue, object command) => Push(command, queue);
    public object? LaterOn(string queue, object delay, object command) => Later(delay, command, queue);
    public object? PushRaw(string payload, string? queue = null, IReadOnlyDictionary<string, object?>? options = null) => null;
    public void Bulk(IReadOnlyList<object> commands, string? queue = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        foreach (var command in commands) Push(command, queue);
    }
    public QueueJob? Pop(string? queue = null) => null;
    public long Size(string? queue = null) => 0;
    public long PendingSize(string? queue = null) => 0;
    public long DelayedSize(string? queue = null) => 0;
    public long ReservedSize(string? queue = null) => 0;
    public long TotalSize() => 0;
    public long TotalPendingSize() => 0;
    public long TotalDelayedSize() => 0;
    public long TotalReservedSize() => 0;
    public long? CreationTimeOfOldestPendingJob(string? queue = null) => null;
    public IReadOnlyList<InspectedJob> PendingJobs(string? queue = null) => [];
    public IReadOnlyList<InspectedJob> DelayedJobs(string? queue = null) => [];
    public IReadOnlyList<InspectedJob> ReservedJobs(string? queue = null) => [];
    public IReadOnlyList<InspectedJob> AllPendingJobs() => [];
    public IReadOnlyList<InspectedJob> AllDelayedJobs() => [];
    public IReadOnlyList<InspectedJob> AllReservedJobs() => [];
    public object? GetJobExpiration(object command) => QueueConfiguration.Expiration(command, clock);
}
