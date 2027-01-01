namespace LaravelDotnet.Queue.Events;

public sealed record QueuePaused(string Connection, string Queue, object? Ttl = null);
public sealed record QueueResumed(string Connection, string Queue);
public sealed record QueuesPaused();
public sealed record QueuesResumed();
