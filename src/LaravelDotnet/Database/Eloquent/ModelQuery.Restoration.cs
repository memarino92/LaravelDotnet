namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public T RestoreOrCreate(IReadOnlyDictionary<string, object?>? attributes = null,
        IReadOnlyDictionary<string, object?>? values = null) =>
        RestoreOrCreate(attributes ?? new Dictionary<string, object?>(), () => values ?? new Dictionary<string, object?>());

    public virtual T RestoreOrCreate(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(valuesFactory);
        EnsureSoftDeletes();
        WithTrashed();
        return RestoreRetrievedModel(FirstOrCreate(attributes, valuesFactory));
    }

    public T CreateOrRestore(IReadOnlyDictionary<string, object?>? attributes = null,
        IReadOnlyDictionary<string, object?>? values = null) =>
        CreateOrRestore(attributes ?? new Dictionary<string, object?>(), () => values ?? new Dictionary<string, object?>());

    public virtual T CreateOrRestore(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(valuesFactory);
        EnsureSoftDeletes();
        WithTrashed();
        return RestoreRetrievedModel(CreateOrFirst(attributes, valuesFactory));
    }

    protected static void EnsureSoftDeletes()
    {
        if (!new T().UsesSoftDeletes) throw new InvalidOperationException("This model does not use soft deletes.");
    }

    protected T RestoreRetrievedModel(T model)
    {
        model.Restore(connection, transaction);
        return model;
    }
}
