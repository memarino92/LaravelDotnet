namespace LaravelDotnet.Database.Eloquent;

public sealed class ModelNotFoundException(Type modelType, IReadOnlyList<object?>? ids = null, string? message = null)
    : InvalidOperationException(message ?? $"No query results for model [{modelType.FullName}].")
{
    public Type ModelType { get; } = modelType;
    public IReadOnlyList<object?> Ids { get; } = ids?.ToArray() ?? [];
}
