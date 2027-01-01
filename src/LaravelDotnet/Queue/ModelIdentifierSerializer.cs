using LaravelDotnet.Database.Eloquent;

namespace LaravelDotnet.Queue;

/// <summary>Converts direct queueable property values to model identifiers.</summary>
public sealed class ModelIdentifierSerializer
{
    public object? Serialize(object? value, bool withRelations = true)
    {
        if (value is IQueueableCollection collection)
            return new ModelIdentifier(collection.GetQueueableClass(), collection.GetQueueableIds().ToArray(),
                withRelations ? collection.GetQueueableRelations() : [], collection.GetQueueableConnection())
                .UseCollectionClass(value.GetType() == typeof(ModelCollection) ? null : value.GetType());
        if (value is IQueueableEntity entity)
            return new ModelIdentifier(value.GetType(), entity.GetQueueableId(),
                withRelations ? entity.GetQueueableRelations() : [], entity.GetQueueableConnection());
        return value;
    }
}
