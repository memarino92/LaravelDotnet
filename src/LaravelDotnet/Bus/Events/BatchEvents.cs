namespace LaravelDotnet.Bus.Events;
public sealed record BatchDispatched(Batch Batch);
public sealed record BatchStarted(Batch Batch);
public sealed record BatchFinished(Batch Batch);
public sealed record BatchCanceled(Batch Batch, Exception? Exception = null);
