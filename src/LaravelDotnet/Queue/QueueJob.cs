using LaravelDotnet.Support;
using LaravelDotnet.Queue.Events;

namespace LaravelDotnet.Queue;

public interface IInteractsWithQueue { QueueJob? Job { get; set; } }
public interface IShouldQueueAfterCommit : IShouldQueue { }
public interface IShouldBeUnique { }
public interface IUniqueJobLock { void Release(object command); }
public sealed class ManuallyFailedException : Exception { public ManuallyFailedException() : base("") { } }

public sealed class QueueJob
{
    private readonly Dictionary<string, object?> payload;
    private readonly Action<Exception?> failed;
    private readonly Action<JobFailed> dispatchFailed;
    internal QueueJob(Dictionary<string, object?> payload, string rawBody, string? connection, Action<Exception?> failed, Action<JobFailed> dispatchFailed)
    { this.payload = payload; RawBody = rawBody; ConnectionName = connection; this.failed = failed; this.dispatchFailed = dispatchFailed; }
    public string Id => "";
    public string Queue => "sync";
    public string? ConnectionName { get; }
    public int Attempts => 1;
    public bool IsDeleted { get; private set; }
    public bool IsReleased { get; private set; }
    public bool HasFailed { get; private set; }
    public bool IsDeletedOrReleased => IsDeleted || IsReleased;
    public object? ResolvedJob { get; internal set; }
    public string RawBody { get; }
    public Dictionary<string, object?> Payload => Arr.CopyMap(payload);
    public void Delete() => IsDeleted = true;
    public void Release(object? delay = null) => IsReleased = true;
    public void MarkAsFailed() => HasFailed = true;
    public void Fail(Exception? error = null)
    {
        MarkAsFailed(); if (IsDeleted) return;
        try { Delete(); failed(error); }
        finally { dispatchFailed(new(ConnectionName, this, error ?? new ManuallyFailedException())); }
    }
}
