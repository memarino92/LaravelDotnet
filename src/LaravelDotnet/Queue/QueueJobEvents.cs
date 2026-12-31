namespace LaravelDotnet.Queue.Events;

public sealed record JobProcessing(string? ConnectionName, QueueJob Job);
public sealed record JobProcessed(string? ConnectionName, QueueJob Job, double? Duration = null);
public sealed record JobExceptionOccurred(string? ConnectionName, QueueJob Job, Exception Exception);
public sealed record JobFailed(string? ConnectionName, QueueJob Job, Exception Exception);
public sealed record JobAttempted(string? ConnectionName, QueueJob Job, Exception? Exception = null, double? Duration = null, double? MemoryUsage = null)
{ public bool Successful() => !Job.HasFailed && Exception is null; }
