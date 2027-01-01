namespace LaravelDotnet.Queue;

[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class RetryForAttribute(long seconds = 0, long minutes = 0, long hours = 0) : Attribute
{
    public long Seconds { get; } = checked(seconds + checked(minutes * 60) + checked(hours * 3600));
}

public partial class DatabaseQueue
{
    public object? GetJobExpiration(object command) => QueueConfiguration.Expiration(command, time);
}

public sealed partial class SyncQueue
{
    public object? GetJobExpiration(object command) => QueueConfiguration.Expiration(command, time);
}
