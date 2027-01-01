namespace LaravelDotnet.Queue.Events;

public sealed record JobQueueing(string? ConnectionName, string? Queue, object Job, string RawPayload, long? Delay)
{
    public System.Text.Json.JsonElement Payload() { using var json = System.Text.Json.JsonDocument.Parse(RawPayload); return json.RootElement.Clone(); }
}
public sealed record JobQueued(string? ConnectionName, string? Queue, object? Id, object Job, string RawPayload, long? Delay)
{
    public System.Text.Json.JsonElement Payload() { using var json = System.Text.Json.JsonDocument.Parse(RawPayload); return json.RootElement.Clone(); }
}

public sealed record JobProcessing(string? ConnectionName, QueueJob Job);
public sealed record JobPopping(string? ConnectionName, string Queue);
public sealed record JobPopped(string? ConnectionName, QueueJob Job);
public sealed record JobInterrupted(string? ConnectionName, QueueJob Job, int Signal);
public sealed record JobReleased(string? ConnectionName, QueueJob Job);
public sealed record JobReleasedAfterException(string? ConnectionName, QueueJob Job, int Backoff, Exception Exception);
public sealed record WorkerQueuePaused(string? ConnectionName, string Queue);
public sealed record WorkerQueueResumed(string? ConnectionName, string Queue);
public sealed record JobProcessed(string? ConnectionName, QueueJob Job, double? Duration = null);
public sealed record JobExceptionOccurred(string? ConnectionName, QueueJob Job, Exception Exception);
public sealed record JobFailed(string? ConnectionName, QueueJob Job, Exception Exception);
public sealed record JobAttempted(string? ConnectionName, QueueJob Job, Exception? Exception = null, double? Duration = null, double? MemoryUsage = null)
{ public bool Successful() => !Job.HasFailed && Exception is null; }

public sealed record JobTimedOut(string? ConnectionName, QueueJob Job, int Timeout);
public sealed record JobRetryRequested(Failed.FailedJob Job);
