namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public IReadOnlyList<T> FindMany<TId>(IEnumerable<TId> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var keys = ids.ToArray();
        if (keys.Length == 0) return [];
        QueryBuilder.WhereIn(QualifyColumn(new T().KeyName), keys);
        return Get();
    }

    public IReadOnlyList<T> FindOrFailMany<TId>(IEnumerable<TId> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var keys = ids.Cast<object?>().ToArray();
        var models = FindMany(keys);
        if (models.Count != keys.Select(MatchKey).Distinct(StringComparer.Ordinal).Count())
        {
            var found = models.Select(model => MatchKey(model.GetKey())).ToHashSet(StringComparer.Ordinal);
            throw new ModelNotFoundException(typeof(T), keys.Where(key => !found.Contains(MatchKey(key))).ToArray());
        }
        return models;
    }

    public T FindOrNew(object id) => Find(id) ?? Make();

    public T FindOr(object id, Func<T> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return Find(id) ?? fallback();
    }

    public T FirstOr(Func<T> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return First() ?? fallback();
    }

    public T Sole()
    {
        var models = Limit(2).Get();
        return models.Count switch
        {
            0 => throw new ModelNotFoundException(typeof(T)),
            1 => models[0],
            _ => throw new MultipleRecordsFoundException(models.Count)
        };
    }

    public T FindSole(object id) => Where(QualifyColumn(new T().KeyName), id).Sole();

    public T FirstOrNew(IReadOnlyDictionary<string, object?>? attributes = null,
        IReadOnlyDictionary<string, object?>? values = null) =>
        FirstOrNew(attributes ?? new Dictionary<string, object?>(), () => values ?? new Dictionary<string, object?>());

    public T FirstOrNew(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(valuesFactory);
        foreach (var (key, value) in attributes) Where(key, value);
        if (First() is { } found) return found;
        var values = new Dictionary<string, object?>(attributes, StringComparer.Ordinal);
        foreach (var (key, value) in valuesFactory()) values[key] = value;
        return NewModelInstance(values, prepare: true);
    }

    protected T NewModelInstance(IReadOnlyDictionary<string, object?> attributes, bool prepare = false, bool force = false)
    {
        var model = new T { EventDispatcher = EventDispatcher };
        model.MergeCasts(queryCasts);
        var values = GetCreationAttributes(attributes, force);
        if (force) model.ForceFill(values);
        else model.Fill(values);
        if (prepare) PrepareForCreate(model);
        return model;
    }
}
