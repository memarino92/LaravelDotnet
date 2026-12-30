namespace LaravelDotnet.Database.Eloquent;

public partial class BelongsToManyRelation<T> where T : Model, new()
{
    public override T RestoreOrCreate(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory) => RestoreOrCreate(attributes, valuesFactory, null);

    public T RestoreOrCreate(IReadOnlyDictionary<string, object?> attributes,
        IReadOnlyDictionary<string, object?> values, IReadOnlyDictionary<string, object?>? pivotAttributes) =>
        RestoreOrCreate(attributes, () => values, pivotAttributes);

    public T RestoreOrCreate(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory, IReadOnlyDictionary<string, object?>? pivotAttributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(valuesFactory);
        EnsureSoftDeletes();
        WithTrashed();
        return RestoreRetrievedModel(FirstOrCreate(attributes, valuesFactory, pivotAttributes));
    }

    public override T CreateOrRestore(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory) => CreateOrRestore(attributes, valuesFactory, null);

    public T CreateOrRestore(IReadOnlyDictionary<string, object?> attributes,
        IReadOnlyDictionary<string, object?> values, IReadOnlyDictionary<string, object?>? pivotAttributes) =>
        CreateOrRestore(attributes, () => values, pivotAttributes);

    public T CreateOrRestore(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory, IReadOnlyDictionary<string, object?>? pivotAttributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(valuesFactory);
        EnsureSoftDeletes();
        WithTrashed();
        return RestoreRetrievedModel(CreateOrFirst(attributes, valuesFactory, pivotAttributes));
    }
}
