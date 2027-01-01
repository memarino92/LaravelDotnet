namespace LaravelDotnet.Queue;

public interface IQueueableEntity
{
    object? GetQueueableId();
    IReadOnlyList<string> GetQueueableRelations();
    string? GetQueueableConnection();
}

public interface IQueueableCollection
{
    Type? GetQueueableClass();
    IReadOnlyList<object?> GetQueueableIds();
    IReadOnlyList<string> GetQueueableRelations();
    string? GetQueueableConnection();
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property | AttributeTargets.Field, Inherited = true)]
public sealed class WithoutRelationsAttribute : Attribute { }
