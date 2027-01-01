namespace LaravelDotnet.Queue;

public interface IQueueableOptionsProvider
{
    IReadOnlyDictionary<string, object?> GetQueueableOptions(object? command, string? queue, string payload);
}

public sealed partial class SqsQueue : IQueueableOptionsProvider
{
    IReadOnlyDictionary<string, object?> IQueueableOptionsProvider.GetQueueableOptions(object? command, string? queue, string payload) =>
        GetQueueableOptions(command ?? "", queue, payload);
}
