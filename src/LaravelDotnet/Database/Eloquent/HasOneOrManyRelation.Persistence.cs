namespace LaravelDotnet.Database.Eloquent;

public abstract partial class HasOneOrManyRelation<T> where T : Model, new()
{
    public T? SaveQuietly(T model)
    {
        ArgumentNullException.ThrowIfNull(model);
        PrepareForCreate(model);
        model.EventDispatcher ??= EventDispatcher;
        return model.SaveQuietly(connection, transaction) ? model : null;
    }

    public IReadOnlyList<T> SaveManyQuietly(IEnumerable<T> models)
    {
        ArgumentNullException.ThrowIfNull(models);
        var items = models.ToArray();
        foreach (var model in items) SaveQuietly(model);
        return items;
    }

    public IReadOnlyList<T> CreateManyQuietly(IEnumerable<IReadOnlyDictionary<string, object?>> records) =>
        CreateBatch(records, CreateQuietly);

    public IReadOnlyList<T> ForceCreateMany(IEnumerable<IReadOnlyDictionary<string, object?>> records) =>
        CreateBatch(records, ForceCreate);

    public IReadOnlyList<T> ForceCreateManyQuietly(IEnumerable<IReadOnlyDictionary<string, object?>> records) =>
        CreateBatch(records, ForceCreateQuietly);

    private static IReadOnlyList<T> CreateBatch(IEnumerable<IReadOnlyDictionary<string, object?>> records,
        Func<IReadOnlyDictionary<string, object?>, T> create)
    {
        ArgumentNullException.ThrowIfNull(records);
        var items = new List<T>();
        foreach (var attributes in records) items.Add(create(attributes));
        return items;
    }
}
