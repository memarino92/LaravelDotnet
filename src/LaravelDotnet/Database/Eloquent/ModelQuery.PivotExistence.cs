namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WhereHasBelongsToMany<TRelated>(Action<BelongsToManyRelation<TRelated>>? configure = null,
        string? table = null, string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddPivotExistence(configure, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, comparison, count, false);

    public ModelQuery<T> OrWhereHasBelongsToMany<TRelated>(Action<BelongsToManyRelation<TRelated>>? configure = null,
        string? table = null, string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddPivotExistence(configure, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, comparison, count, true);

    public ModelQuery<T> WhereDoesntHaveBelongsToMany<TRelated>(Action<BelongsToManyRelation<TRelated>>? configure = null,
        string? table = null, string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null) where TRelated : Model, new() =>
        AddPivotExistence(configure, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, "<", 1, false);

    private ModelQuery<T> AddPivotExistence<TRelated>(Action<BelongsToManyRelation<TRelated>>? configure,
        string? table, string? foreignPivotKey, string? relatedPivotKey, string? parentKey, string? relatedKey,
        string comparison, long count, bool or) where TRelated : Model, new()
    {
        var scope = NewRelationshipScope<TRelated>();
        var relation = BelongsToManyRelation<TRelated>.CreateRelation(new T(), connection, table,
            foreignPivotKey, relatedPivotKey, parentKey, relatedKey, transaction, false, scope.Alias, scope.Path);
        return AddPivotRelationshipPredicate<TRelated, BelongsToManyRelation<TRelated>>(relation, configure, comparison, count, or);
    }

    private ModelQuery<T> AddPivotRelationshipPredicate<TRelated, TRelation>(TRelation relation, Action<TRelation>? configure,
        string comparison, long count, bool or) where TRelated : Model, new() where TRelation : BelongsToManyRelation<TRelated>
    {
        relation.EventDispatcher = EventDispatcher;
        var beforeCallback = relation.QueryBuilder.WhereClauseCount;
        configure?.Invoke(relation);
        relation.QueryBuilder.GroupWhereClauses(beforeCallback);
        relation.QueryBuilder.WhereColumn(relation.PivotTable + "." + relation.ForeignPivotKey, Qualify(relation.ParentKey));
        return AddRelationshipPredicate<TRelated>(relation, comparison, count, or);
    }

    public ModelQuery<T> WhereHasMorphToMany<TRelated>(string morphName, Action<MorphToManyRelation<TRelated>>? configure = null,
        string? table = null, string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddMorphPivotExistence(morphName, configure, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey,
            typeColumn, false, comparison, count);

    public ModelQuery<T> WhereDoesntHaveMorphToMany<TRelated>(string morphName, Action<MorphToManyRelation<TRelated>>? configure = null,
        string? table = null, string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null) where TRelated : Model, new() =>
        AddMorphPivotExistence(morphName, configure, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey,
            typeColumn, false, "<", 1);

    public ModelQuery<T> WhereHasMorphedByMany<TRelated>(string morphName, Action<MorphToManyRelation<TRelated>>? configure = null,
        string? table = null, string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddMorphPivotExistence(morphName, configure, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey,
            typeColumn, true, comparison, count);

    public ModelQuery<T> WhereDoesntHaveMorphedByMany<TRelated>(string morphName, Action<MorphToManyRelation<TRelated>>? configure = null,
        string? table = null, string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null) where TRelated : Model, new() =>
        AddMorphPivotExistence(morphName, configure, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey,
            typeColumn, true, "<", 1);

    private ModelQuery<T> AddMorphPivotExistence<TRelated>(string morphName, Action<MorphToManyRelation<TRelated>>? configure,
        string? table, string? foreignPivotKey, string? relatedPivotKey, string? parentKey, string? relatedKey,
        string? typeColumn, bool inverse, string comparison, long count) where TRelated : Model, new()
    {
        var scope = NewRelationshipScope<TRelated>();
        var relation = MorphToManyRelation<TRelated>.CreateMorphRelation(new T(), connection, morphName, table,
            foreignPivotKey, relatedPivotKey, parentKey, relatedKey, typeColumn, inverse, transaction, false, scope.Alias, scope.Path);
        return AddPivotRelationshipPredicate<TRelated, MorphToManyRelation<TRelated>>(relation, configure, comparison, count, false);
    }

    public ModelQuery<T> WhereHasMorphMany<TRelated>(string morphName, Action<ModelQuery<TRelated>>? configure = null,
        string? typeColumn = null, string? idColumn = null, string? localKey = null,
        string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddMorphChildExistence(morphName, configure, typeColumn, idColumn, localKey, comparison, count);

    public ModelQuery<T> WhereDoesntHaveMorphMany<TRelated>(string morphName, Action<ModelQuery<TRelated>>? configure = null,
        string? typeColumn = null, string? idColumn = null, string? localKey = null) where TRelated : Model, new() =>
        AddMorphChildExistence(morphName, configure, typeColumn, idColumn, localKey, "<", 1);

    public ModelQuery<T> WhereHasMorphOne<TRelated>(string morphName, Action<ModelQuery<TRelated>>? configure = null,
        string? typeColumn = null, string? idColumn = null, string? localKey = null,
        string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddMorphChildExistence(morphName, configure, typeColumn, idColumn, localKey, comparison, count);

    private ModelQuery<T> AddMorphChildExistence<TRelated>(string morphName, Action<ModelQuery<TRelated>>? configure,
        string? typeColumn, string? idColumn, string? localKey, string comparison, long count) where TRelated : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(morphName);
        var related = NewRelatedQuery<TRelated>();
        related.ForOneOfMany([idColumn ?? morphName + "_id", typeColumn ?? morphName + "_type"]);
        configure?.Invoke(related);
        related.QueryBuilder.GroupWhereClauses();
        related.QueryBuilder.Where(related.Qualify(typeColumn ?? morphName + "_type"), new T().MorphClass)
            .WhereColumn(related.Qualify(idColumn ?? morphName + "_id"), Qualify(localKey ?? new T().KeyName));
        return AddRelationshipPredicate(related, comparison, count, false);
    }
}
