using LaravelDotnet.Database.Eloquent;

namespace LaravelDotnet.Queue;

/// <summary>Converts direct queueable property values to model identifiers.</summary>
public sealed class ModelIdentifierSerializer(MorphMap? morphMap = null)
{
    private ModelIdentifier Alias(ModelIdentifier identifier)
    {
        if (identifier.Class is not null) identifier.MorphAlias = morphMap?.GetMorphAlias(identifier.Class);
        return identifier;
    }
    public object? Serialize(object? value, bool withRelations = true)
    {
        if (value is IQueueableCollection collection)
            return Alias(new ModelIdentifier(collection.GetQueueableClass(), collection.GetQueueableIds().ToArray(),
                withRelations ? collection.GetQueueableRelations() : [], collection.GetQueueableConnection())
                .UseCollectionClass(value.GetType() == typeof(ModelCollection) ? null : value.GetType()));
        if (value is IQueueableEntity entity)
            return Alias(new ModelIdentifier(value.GetType(), entity.GetQueueableId(),
                withRelations ? entity.GetQueueableRelations() : [], entity.GetQueueableConnection()));
        return value;
    }
}
