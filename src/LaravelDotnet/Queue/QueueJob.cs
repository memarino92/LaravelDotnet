using LaravelDotnet.Support;
using LaravelDotnet.Queue.Events;

namespace LaravelDotnet.Queue;

public interface IInteractsWithQueue { QueueJob? Job { get; set; } }
public interface IShouldQueueAfterCommit : IShouldQueue { }
public interface IShouldBeUnique { }
public interface IUniqueJobLock { void Release(object command); }
public sealed class ManuallyFailedException : Exception { public ManuallyFailedException() : base("") { } public ManuallyFailedException(string message) : base(message) { } }

public class QueueJob
{
    private readonly Dictionary<string, object?> payload;
    private readonly Action<Exception?> failed;
    private readonly Action<JobFailed> dispatchFailed;
    private object? runningCommand;
    private readonly Lock runningCommandGate = new();
    private int pendingInterruptions;
    private TaskCompletionSource? interruptionCompletion;
    internal QueueJob(Dictionary<string, object?> payload, string rawBody, string? connection, Action<Exception?> failed, Action<JobFailed> dispatchFailed)
    { this.payload = payload; RawBody = rawBody; ConnectionName = connection; this.failed = failed; this.dispatchFailed = dispatchFailed; }
    protected QueueJob() : this(new(), "", null, _ => { }, _ => { }) { }
    public virtual object? Backoff => Payload.GetValueOrDefault("backoff") ?? Payload.GetValueOrDefault("delay");
    public virtual string Id => "";
    public virtual string? Uuid => Payload.GetValueOrDefault("uuid") is { } value ? DataString.Read(value, false) : null;
    public virtual string? Queue => "sync";
    public virtual string? ConnectionName { get; }
    public virtual int Attempts => 1;
    public virtual int? Timeout => Payload.GetValueOrDefault("timeout") is { } value ? Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) : null;
    public virtual bool ShouldFailOnTimeout => Arr.Truthy(Payload.GetValueOrDefault("failOnTimeout"));
    public virtual int? MaxTries => Payload.GetValueOrDefault("maxTries") is { } value ? Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) : null;
    public virtual int? MaxExceptions => Payload.GetValueOrDefault("maxExceptions") is { } value ? Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) : null;
    public virtual long? RetryUntil => Payload.GetValueOrDefault("retryUntil") is { } value ? Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture) : null;
    public virtual string ResolveName() => DataString.Read(Payload.GetValueOrDefault("displayName") ?? GetType().Name, false) ?? "";
    internal virtual void PrepareForExecution(IServiceProvider services) { }
    public virtual ValueTask FireAsync(IServiceProvider services) => throw new NotSupportedException("This job does not implement worker execution.");
    public bool IsDeleted { get; protected set; }
    public bool IsReleased { get; protected set; }
    public bool HasFailed { get; protected set; }
    public bool IsDeletedOrReleased => IsDeleted || IsReleased;
    public object? ResolvedJob { get; internal set; }
    public virtual object? GetRunningCommand() { lock (runningCommandGate) return runningCommand; }
    internal void SetRunningCommand(object? command) { lock (runningCommandGate) runningCommand = command; }
    internal IInterruptible? BeginInterruption()
    {
        lock (runningCommandGate)
        {
            if (GetRunningCommand() is not IInterruptible command) return null;
            if (pendingInterruptions++ == 0) interruptionCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return command;
        }
    }
    internal void HoldRunningCompletion()
    {
        lock (runningCommandGate) { if (pendingInterruptions++ == 0) interruptionCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously); }
    }
    internal void EndInterruption()
    {
        TaskCompletionSource? completed = null;
        lock (runningCommandGate) { if (--pendingInterruptions == 0) { completed = interruptionCompletion; interruptionCompletion = null; } }
        completed?.TrySetResult();
    }
    internal async ValueTask ClearRunningCommandAsync()
    {
        Task? pending;
        lock (runningCommandGate) { runningCommand = null; pending = interruptionCompletion?.Task; }
        if (pending is not null) await pending.ConfigureAwait(false);
    }
    public virtual string RawBody { get; }
    public virtual Dictionary<string, object?> Payload => Arr.CopyMap(payload);
    public virtual void Delete() => IsDeleted = true;
    public void Release() => Release(0);
    public virtual void Release(object? delay) => IsReleased = true;
    public void MarkAsFailed() => HasFailed = true;
    public virtual void Fail(Exception? error = null)
    {
        MarkAsFailed(); if (IsDeleted) return;
        try { Delete(); OnFailed(error); }
        finally { dispatchFailed(new(ConnectionName, this, error ?? new ManuallyFailedException())); }
    }
    protected virtual void OnFailed(Exception? error) => failed(error);
}
