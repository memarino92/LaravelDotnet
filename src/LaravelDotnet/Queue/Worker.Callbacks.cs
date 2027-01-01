using System.Diagnostics.CodeAnalysis;

namespace LaravelDotnet.Queue;

public delegate QueueJob? QueuePop(string queue, int index = 0);
public delegate ValueTask<QueueJob?> WorkerPopCallback(QueuePop pop, string queues);

public partial class Worker
{
    private static readonly AsyncLocal<IReadOnlyDictionary<string, WorkerPopCallback>?> PopCallbacks = new();
    private static readonly AsyncLocal<Action<int>?> KillCallback = new();
    public string? Name { get; private set; }
    public Worker SetName(string? name) { Name = name; return this; }
    public static void PopUsing(string workerName, WorkerPopCallback? callback)
    {
        ArgumentNullException.ThrowIfNull(workerName);
        var callbacks = PopCallbacks.Value is { } current ? new Dictionary<string, WorkerPopCallback>(current, StringComparer.Ordinal) : new(StringComparer.Ordinal);
        if (callback is null) callbacks.Remove(workerName); else callbacks[workerName] = callback;
        PopCallbacks.Value = callbacks;
    }
    public static void KillUsing(Action<int>? callback) => KillCallback.Value = callback;
    [DoesNotReturn]
    public void Kill(int status = 0, WorkerOptions? options = null, WorkerStopReason? reason = null, string? connectionName = null, string? queues = null)
    {
        Stop(status, options, reason, connectionName, queues); KillCallback.Value?.Invoke(status); TerminateProcess(status);
    }
    [DoesNotReturn]
    protected virtual void TerminateProcess(int status) => Environment.Exit(status);
}
