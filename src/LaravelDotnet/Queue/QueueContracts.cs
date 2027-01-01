namespace LaravelDotnet.Queue;

public interface IShouldQueue { }

public interface IQueue
{
    object? Push(object command, string? queue = null);
    object? Later(object delay, object command, string? queue = null);
    void Bulk(IReadOnlyList<object> commands, string? queue = null);
}

public interface IQueueConsumer { QueueJob? Pop(string? queue = null); }
public interface IIndexedQueueConsumer : IQueueConsumer { QueueJob? Pop(string queue, int index); }

public interface ICustomQueueable
{
    object? Queue(IQueue queue, object command);
}

[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class ConnectionAttribute(object connection) : Attribute { public string Connection { get; } = QueueOption.Required(connection); }
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class QueueAttribute(object queue) : Attribute { public string Queue { get; } = QueueOption.Required(queue); }
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class DeleteWhenMissingModelsAttribute : Attribute { }
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class DelayAttribute(double seconds) : Attribute { public double Seconds { get; } = seconds; }

[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class UniqueForAttribute(double seconds) : Attribute { public double Seconds { get; } = seconds; }

[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class DebounceForAttribute(int seconds, int maxWait = -1) : Attribute
{ public int Seconds { get; } = seconds; public int? MaxWait { get; } = maxWait == -1 ? null : maxWait; }

/// <summary>Queue options independent of the IShouldQueue dispatch marker.</summary>
public abstract partial class Queueable
{
    private string? connection, queue;
    private object? delay;
    private readonly HashSet<string> overrides = new(StringComparer.Ordinal);
    public string? Connection { get => connection; set { connection = value; overrides.Add(nameof(Connection)); } }
    public string? Queue { get => queue; set { queue = value; overrides.Add(nameof(Queue)); } }
    public object? Delay { get => delay; set { delay = value; overrides.Add(nameof(Delay)); } }
    public bool? AfterCommit { get; set; }
    public string UniqueLockOwner { get; set; } = "";
    public Queueable AfterCommitDispatch() { AfterCommit = true; return this; }
    public Queueable BeforeCommitDispatch() { AfterCommit = false; return this; }
    internal string[] ExplicitOptions() => overrides.ToArray();
    internal void RestoreExplicitOptions(IEnumerable<string> names) { overrides.Clear(); overrides.UnionWith(names); }
    internal bool Overrides(string name) => overrides.Contains(name);
    public Queueable OnConnection(object? connection) { Connection = QueueOption.Optional(connection); return this; }
    public Queueable OnQueue(object? queue) { Queue = QueueOption.Optional(queue); return this; }
    public Queueable WithDelay(object? delay) { Delay = delay; return this; }
}
