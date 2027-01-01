namespace LaravelDotnet.Queue.Events;

public sealed record JobDebounced(string? ConnectionName, QueueJob Job, object Command);
