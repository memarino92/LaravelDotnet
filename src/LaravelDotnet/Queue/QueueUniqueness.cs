namespace LaravelDotnet.Queue;

internal interface IQueueUniqueness
{
    bool ShouldBeUnique { get; }
    bool ShouldBeUniqueUntilProcessing { get; }
}

internal static class QueueUniqueness
{
    internal static bool IsUnique(object command) => command is IShouldBeUnique || command is IQueueUniqueness { ShouldBeUnique: true };
    internal static bool UntilProcessing(object command) => command is IShouldBeUniqueUntilProcessing || command is IQueueUniqueness { ShouldBeUniqueUntilProcessing: true };
}
