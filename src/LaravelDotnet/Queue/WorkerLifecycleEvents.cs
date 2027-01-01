namespace LaravelDotnet.Queue.Events;

public sealed record WorkerStarting(string ConnectionName, string Queue, WorkerOptions WorkerOptions);
public sealed record WorkerIdle(string ConnectionName, string Queue, WorkerOptions WorkerOptions);
public sealed record WorkerInterrupted(string? ConnectionName, string? Queue, WorkerOptions? WorkerOptions, int Signal);
public sealed record WorkerPausing(string? ConnectionName, string? Queue, WorkerOptions? WorkerOptions);
public sealed record WorkerResuming(string? ConnectionName, string? Queue, WorkerOptions? WorkerOptions);
public sealed record Looping(string ConnectionName, string Queue, WorkerOptions WorkerOptions);
public sealed record WorkerStopping(int Status, WorkerOptions? WorkerOptions, WorkerStopReason? Reason, int? JobsProcessed, double? LastJobProcessedAt, double? MemoryUsage, string? ConnectionName, string? Queue);
