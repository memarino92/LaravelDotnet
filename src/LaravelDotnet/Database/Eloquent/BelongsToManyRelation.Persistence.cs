namespace LaravelDotnet.Database.Eloquent;

public partial class BelongsToManyRelation<T> where T : Model, new()
{
    private int quietWriteDepth;

    private bool SaveRelatedModel(T model) => quietWriteDepth > 0
        ? model.SaveQuietly(connection, transaction, touch: false)
        : model.Save(connection, transaction, touch: false);

    public T? SaveQuietly(T model, IReadOnlyDictionary<string, object?>? pivotAttributes = null, bool touch = true) =>
        WithoutRelationEvents(() => Save(model, pivotAttributes, touch));

    public override T CreateQuietly(IReadOnlyDictionary<string, object?> attributes) => CreateQuietly(attributes, null);

    public T CreateQuietly(IReadOnlyDictionary<string, object?> attributes,
        IReadOnlyDictionary<string, object?>? pivotAttributes = null, bool touch = true) =>
        WithoutRelationEvents(() => Create(attributes, pivotAttributes, touch));

    public IReadOnlyList<T> SaveMany(IEnumerable<T> models,
        IEnumerable<IReadOnlyDictionary<string, object?>>? pivotAttributes = null)
    {
        ArgumentNullException.ThrowIfNull(models);
        var items = models.ToArray();
        using var joinings = pivotAttributes?.GetEnumerator();
        foreach (var model in items)
            Save(model, joinings?.MoveNext() == true ? joinings.Current : null, touch: false);
        TouchIfTouching();
        return items;
    }

    public IReadOnlyList<T> CreateMany(IEnumerable<IReadOnlyDictionary<string, object?>> records,
        IEnumerable<IReadOnlyDictionary<string, object?>>? pivotAttributes = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        var items = new List<T>();
        using var joinings = pivotAttributes?.GetEnumerator();
        foreach (var attributes in records)
            items.Add(Create(attributes, joinings?.MoveNext() == true ? joinings.Current : null, touch: false));
        TouchIfTouching();
        return items;
    }

    public IReadOnlyList<T> SaveManyQuietly(IEnumerable<T> models,
        IEnumerable<IReadOnlyDictionary<string, object?>>? pivotAttributes = null) =>
        WithoutRelationEvents(() => SaveMany(models, pivotAttributes));

    public IReadOnlyList<T> CreateManyQuietly(IEnumerable<IReadOnlyDictionary<string, object?>> records,
        IEnumerable<IReadOnlyDictionary<string, object?>>? pivotAttributes = null) =>
        WithoutRelationEvents(() => CreateMany(records, pivotAttributes));

    private TResult WithoutRelationEvents<TResult>(Func<TResult> action)
    {
        quietWriteDepth++;
        try { return Parent.WithoutModelEvents(action); }
        finally { quietWriteDepth--; }
    }
}
