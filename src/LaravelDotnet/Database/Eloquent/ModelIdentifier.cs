namespace LaravelDotnet.Database.Eloquent;

/// <summary>Model identity and loaded relation names captured independently of model attributes.</summary>
public sealed class ModelIdentifier(Type? modelClass, object? id, IEnumerable<string> relations, string? connection)
{
    public string? MorphAlias { get; set; }
    public Type? Class { get; set; } = modelClass;
    public object? Id { get; set; } = id;
    public string[] Relations { get; set; } = relations.ToArray();
    public string? Connection { get; set; } = connection;
    public Type? CollectionClass { get; set; }
    public ModelIdentifier UseCollectionClass(Type? collectionClass) { CollectionClass = collectionClass; return this; }
    public Type? GetClass(MorphMap? morphMap = null) => MorphAlias is not null ? morphMap?.GetMorphedModel(MorphAlias) ?? throw new InvalidOperationException($"Morph alias [{MorphAlias}] is not registered for queued model restoration.") : Class;
}
