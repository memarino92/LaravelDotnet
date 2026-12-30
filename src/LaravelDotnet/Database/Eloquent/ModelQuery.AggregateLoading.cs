namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public IReadOnlyList<T> LoadAggregates(IReadOnlyList<T> models)
    {
        ArgumentNullException.ThrowIfNull(models);
        if (models.Count == 0 || aggregateAliases.Count == 0) return models;
        var keyed = models.Where(model => model.GetKey() is not null).ToArray();
        if (keyed.Length == 0) return models;
        var keyName = new T().KeyName;
        var query = QueryBuilder.AggregateLoadingQuery(keyName, aggregateAliases);
        query.WhereIn(keyName, keyed.Select(model => model.GetKey()).Distinct());
        var rows = query.Get(connection, transaction: transaction)
            .ToDictionary(row => MatchKey(row[keyName])!, StringComparer.Ordinal);
        foreach (var model in keyed)
            if (!rows.ContainsKey(MatchKey(model.GetKey())!)) throw new ModelNotFoundException(typeof(T), [model.GetKey()]);
        var aliases = aggregateAliases.ToArray();
        foreach (var model in keyed)
        {
            var row = rows[MatchKey(model.GetKey())!];
            model.ForceFill(aliases.ToDictionary(alias => alias, alias => row[alias], StringComparer.Ordinal));
            model.SyncOriginalAttributes(aliases);
            model.MergeCasts(queryCasts);
        }
        return models;
    }

    public T LoadAggregates(T model)
    {
        ArgumentNullException.ThrowIfNull(model);
        LoadAggregates(new[] { model });
        return model;
    }
}
