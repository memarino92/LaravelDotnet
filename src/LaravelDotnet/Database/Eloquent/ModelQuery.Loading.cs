namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    private bool deferNestedEagerLoads { get => queryState.deferNestedEagerLoads; set => queryState.deferNestedEagerLoads = value; }
    internal bool SkipEagerLoads { get => queryState.SkipEagerLoads; set => queryState.SkipEagerLoads = value; }
    private sealed class EagerLoad(Action<IReadOnlyList<T>> load)
    {
        public Action<IReadOnlyList<T>> Load { get; } = load;
        public Action<IReadOnlyList<T>>? Nested { get; set; }
    }

    private void RegisterEagerLoad(string name, Action<IReadOnlyList<T>> load) => eagerLoads[name] = new(load);

    private static IEnumerable<TRelated> CachedModels<TRelated>(object? value) where TRelated : Model
    {
        if (value is TRelated model) return [model];
        return value is IEnumerable<Model> models ? models.OfType<TRelated>() : [];
    }

    private void SetNestedLoader<TRelated, TQuery>(string name, Func<TQuery> factory, Action<TQuery>? configure)
        where TRelated : Model, new() where TQuery : ModelQuery<TRelated>
    {
        if (configure is null) return;
        eagerLoads[name].Nested = parents =>
        {
            var related = parents.SelectMany(parent => CachedModels<TRelated>(parent.GetRelation(name)))
                .Distinct<TRelated>(ReferenceEqualityComparer.Instance).ToArray();
            if (related.Length == 0) return;
            var query = factory();
            query.EventDispatcher = EventDispatcher;
            configure(query);
            query.LoadMissing(related);
        };
    }

    public IReadOnlyList<T> Load(IReadOnlyList<T> models)
    {
        ArgumentNullException.ThrowIfNull(models);
        if (models.Count > 0)
            foreach (var definition in eagerLoads.Values.ToArray()) definition.Load(models);
        return models;
    }

    public T Load(T model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Load(new[] { model });
        return model;
    }

    public IReadOnlyList<T> LoadMissing(IReadOnlyList<T> models)
    {
        ArgumentNullException.ThrowIfNull(models);
        if (models.Count == 0) return models;
        foreach (var (name, definition) in eagerLoads.ToArray())
        {
            var missing = models.Where(model => !model.RelationLoaded(name)).ToArray();
            if (missing.Length > 0)
            {
                var previous = deferNestedEagerLoads;
                try { deferNestedEagerLoads = true; definition.Load(missing); }
                finally { deferNestedEagerLoads = previous; }
            }
            definition.Nested?.Invoke(models);
        }
        return models;
    }

    public T LoadMissing(T model)
    {
        ArgumentNullException.ThrowIfNull(model);
        LoadMissing(new[] { model });
        return model;
    }
}
