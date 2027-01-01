namespace LaravelDotnet.Queue.Events;

public sealed record QueueFailedOver(string? ConnectionName, object Command, Exception Exception);
