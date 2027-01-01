namespace LaravelDotnet.Queue.Events;

public sealed record QueueBusy(string ConnectionName, string Queue, long Size);
