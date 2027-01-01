using System.Runtime.ExceptionServices;
using LaravelDotnet.Events;
using LaravelDotnet.Queue.Events;

namespace LaravelDotnet.Queue;

/// <summary>Retries submissions in connection order; reads always use the first connection.</summary>
public sealed class FailoverQueue : IQueue, IQueueConnection, IQueueConsumer, IQueueInspection, IRawQueue
{
    private readonly Lock gate = new();
    private HashSet<string> failingQueues = new(StringComparer.Ordinal);
    public QueueManager Manager { get; }
    public EventDispatcher Events { get; }
    public IReadOnlyList<string> Connections { get; }
    public string? ConnectionName { get; set; }

    public FailoverQueue(QueueManager manager, EventDispatcher events, IEnumerable<string> connections)
    {
        ArgumentNullException.ThrowIfNull(manager); ArgumentNullException.ThrowIfNull(events); ArgumentNullException.ThrowIfNull(connections);
        Manager = manager; Events = events; Connections = Array.AsReadOnly(connections.ToArray());
    }

    public object? Push(object command, string? queue = null) => Attempt(connection => connection.Push(command, queue), command);
    public object? Later(object delay, object command, string? queue = null) => Attempt(connection => connection.Later(delay, command, queue), command);
    public object? PushRaw(string payload, string? queue = null, IReadOnlyDictionary<string, object?>? options = null) =>
        Attempt(connection => Require<IRawQueue>(connection).PushRaw(payload, queue, options), null);
    public void Bulk(IReadOnlyList<object> commands, string? queue = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        foreach (var command in commands)
            if (QueueConfiguration.Delay(command) is { } delay) Later(delay, command, queue); else Push(command, queue);
    }

    private object? Attempt(Func<IQueue, object?> action, object? command)
    {
        lock (gate)
        {
            Exception? last = null; var failed = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                foreach (var name in Connections)
                {
                    try { return action(Manager.Connection(name)); }
                    catch (Exception error)
                    {
                        last = error; failed.Add(name);
                        if (command is not null && !failingQueues.Contains(name)) Events.DispatchEvent(new QueueFailedOver(name, command, error));
                    }
                }
            }
            finally { failingQueues = failed; }
            if (last is not null) ExceptionDispatchInfo.Capture(last).Throw();
            throw new InvalidOperationException("All failover queue connections failed.");
        }
    }
    private IQueue First => Connections.Count == 0 ? throw new InvalidOperationException("No failover queue connections configured.") : Manager.Connection(Connections[0]);
    private static T Require<T>(IQueue connection) where T : class => connection as T ?? throw new NotSupportedException($"The queue connection does not implement {typeof(T).Name}.");
    private IQueueInspection Inspect => Require<IQueueInspection>(First);
    public QueueJob? Pop(string? queue = null) => Require<IQueueConsumer>(First).Pop(queue);
    public long Size(string? queue = null) => Inspect.Size(queue);
    public long PendingSize(string? queue = null) => Inspect.PendingSize(queue);
    public long DelayedSize(string? queue = null) => Inspect.DelayedSize(queue);
    public long ReservedSize(string? queue = null) => Inspect.ReservedSize(queue);
    public long TotalSize() => Inspect.TotalSize();
    public long TotalPendingSize() => Inspect.TotalPendingSize();
    public long TotalDelayedSize() => Inspect.TotalDelayedSize();
    public long TotalReservedSize() => Inspect.TotalReservedSize();
    public long? CreationTimeOfOldestPendingJob(string? queue = null) => Inspect.CreationTimeOfOldestPendingJob(queue);
    public IReadOnlyList<InspectedJob> PendingJobs(string? queue = null) => Inspect.PendingJobs(queue);
    public IReadOnlyList<InspectedJob> DelayedJobs(string? queue = null) => Inspect.DelayedJobs(queue);
    public IReadOnlyList<InspectedJob> ReservedJobs(string? queue = null) => Inspect.ReservedJobs(queue);
    public IReadOnlyList<InspectedJob> AllPendingJobs() => Inspect.AllPendingJobs();
    public IReadOnlyList<InspectedJob> AllDelayedJobs() => Inspect.AllDelayedJobs();
    public IReadOnlyList<InspectedJob> AllReservedJobs() => Inspect.AllReservedJobs();
}
