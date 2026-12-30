namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WithWhereHas<TRelated>(string name, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        WithWhereHasMany(name, configure, foreignKey, localKey, comparison, count);

    public ModelQuery<T> WithWhereHasMany<TRelated>(string name, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        WithMatchingRelationship<TRelated, ModelQuery<TRelated>>(name, configure,
            filter => WhereHasMany(filter, foreignKey, localKey, comparison, count),
            (cache, load) => WithHasMany(cache, foreignKey, localKey, load));

    public ModelQuery<T> WithWhereHasOne<TRelated>(string name, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string comparison = ">=", long count = 1,
        ModelDefault<TRelated>? defaultModel = null) where TRelated : Model, new() =>
        WithMatchingRelationship<TRelated, ModelQuery<TRelated>>(name, configure,
            filter => WhereHasOne(filter, foreignKey, localKey, comparison, count),
            (cache, load) => WithHasOne(cache, foreignKey, localKey, load, defaultModel));

    public ModelQuery<T> WithWhereHasBelongsTo<TRelated>(string name, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? ownerKey = null, string comparison = ">=", long count = 1,
        ModelDefault<TRelated>? defaultModel = null) where TRelated : Model, new() =>
        WithMatchingRelationship<TRelated, ModelQuery<TRelated>>(name, configure,
            filter => WhereHasBelongsTo(filter, foreignKey ?? new TRelated().GetForeignKey(), ownerKey, comparison, count),
            (cache, load) => WithBelongsTo(cache, foreignKey ?? new TRelated().GetForeignKey(), ownerKey, load, defaultModel));

    public ModelQuery<T> WithWhereHasBelongsToMany<TRelated>(string name, Action<BelongsToManyRelation<TRelated>>? configure = null,
        string? table = null, string? foreignPivotKey = null, string? relatedPivotKey = null,
        string? parentKey = null, string? relatedKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        WithMatchingRelationship<TRelated, BelongsToManyRelation<TRelated>>(name, configure,
            filter => WhereHasBelongsToMany(filter, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, comparison, count),
            (cache, load) => WithBelongsToMany(cache, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, load));

    public ModelQuery<T> WithWhereHasManyThrough<TRelated, TThrough>(string name,
        Action<HasManyThroughRelation<TRelated, TThrough>>? configure = null, string? firstKey = null, string? secondKey = null,
        string? localKey = null, string? secondLocalKey = null, string comparison = ">=", long count = 1)
        where TRelated : Model, new() where TThrough : Model, new() =>
        WithMatchingRelationship<TRelated, HasManyThroughRelation<TRelated, TThrough>>(name, configure,
            filter => WhereHasManyThrough(filter, firstKey, secondKey, localKey, secondLocalKey, comparison, count),
            (cache, load) => WithHasManyThrough(cache, firstKey, secondKey, localKey, secondLocalKey, load));

    public ModelQuery<T> WithWhereHasOneThrough<TRelated, TThrough>(string name,
        Action<HasOneThroughRelation<TRelated, TThrough>>? configure = null, string? firstKey = null, string? secondKey = null,
        string? localKey = null, string? secondLocalKey = null, string comparison = ">=", long count = 1,
        ModelDefault<TRelated>? defaultModel = null) where TRelated : Model, new() where TThrough : Model, new() =>
        WithMatchingRelationship<TRelated, HasOneThroughRelation<TRelated, TThrough>>(name, configure,
            filter => WhereHasOneThrough(filter, firstKey, secondKey, localKey, secondLocalKey, comparison, count),
            (cache, load) => WithHasOneThrough(cache, firstKey, secondKey, localKey, secondLocalKey, load, defaultModel));

    public ModelQuery<T> WithWhereHasMorphMany<TRelated>(string name, string morphName,
        Action<ModelQuery<TRelated>>? configure = null, string? typeColumn = null, string? idColumn = null,
        string? localKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        WithMatchingRelationship<TRelated, ModelQuery<TRelated>>(name, configure,
            filter => WhereHasMorphMany(morphName, filter, typeColumn, idColumn, localKey, comparison, count),
            (cache, load) => WithMorphMany(cache, morphName, typeColumn, idColumn, localKey, load));

    public ModelQuery<T> WithWhereHasMorphOne<TRelated>(string name, string morphName,
        Action<ModelQuery<TRelated>>? configure = null, string? typeColumn = null, string? idColumn = null,
        string? localKey = null, string comparison = ">=", long count = 1, ModelDefault<TRelated>? defaultModel = null)
        where TRelated : Model, new() =>
        WithMatchingRelationship<TRelated, ModelQuery<TRelated>>(name, configure,
            filter => WhereHasMorphOne(morphName, filter, typeColumn, idColumn, localKey, comparison, count),
            (cache, load) => WithMorphOne(cache, morphName, typeColumn, idColumn, localKey, load, defaultModel));

    public ModelQuery<T> WithWhereHasMorphToMany<TRelated>(string name, string morphName,
        Action<MorphToManyRelation<TRelated>>? configure = null, string? table = null, string? foreignPivotKey = null,
        string? relatedPivotKey = null, string? parentKey = null, string? relatedKey = null, string? typeColumn = null,
        string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        WithMatchingRelationship<TRelated, MorphToManyRelation<TRelated>>(name, configure,
            filter => WhereHasMorphToMany(morphName, filter, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, typeColumn, comparison, count),
            (cache, load) => WithMorphToMany(cache, morphName, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, typeColumn, load));

    public ModelQuery<T> WithWhereHasMorphedByMany<TRelated>(string name, string morphName,
        Action<MorphToManyRelation<TRelated>>? configure = null, string? table = null, string? foreignPivotKey = null,
        string? relatedPivotKey = null, string? parentKey = null, string? relatedKey = null, string? typeColumn = null,
        string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        WithMatchingRelationship<TRelated, MorphToManyRelation<TRelated>>(name, configure,
            filter => WhereHasMorphedByMany(morphName, filter, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, typeColumn, comparison, count),
            (cache, load) => WithMorphedByMany(cache, morphName, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, typeColumn, load));

    private ModelQuery<T> WithMatchingRelationship<TRelated, TQuery>(string name, Action<TQuery>? configure,
        Action<Action<TQuery>?> filter, Action<string, Action<TQuery>?> load)
        where TRelated : Model, new() where TQuery : ModelQuery<TRelated>
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var separator = name.IndexOf(':');
        var cache = separator < 0 ? name : name[..separator];
        ArgumentException.ThrowIfNullOrEmpty(cache);
        string[]? columns = null;
        if (separator >= 0)
        {
            columns = name[(separator + 1)..].Split(',', StringSplitOptions.TrimEntries);
            if (columns.Any(string.IsNullOrEmpty)) throw new ArgumentException("Selected relationship columns must not be empty.", nameof(name));
        }
        Action<TQuery>? eager = columns is null && configure is null ? null : query =>
        {
            if (columns is not null) query.QueryBuilder.Select(columns.Select(query.Qualify).ToArray());
            var before = query.QueryBuilder.WhereClauseCount;
            configure?.Invoke(query);
            query.QueryBuilder.GroupWhereClauses(before);
        };
        filter(configure);
        load(cache, eager);
        return this;
    }
}
