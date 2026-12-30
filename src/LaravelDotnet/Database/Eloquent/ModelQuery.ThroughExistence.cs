namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WhereHasManyThrough<TRelated, TThrough>(Action<HasManyThroughRelation<TRelated, TThrough>>? configure = null,
        string? firstKey = null, string? secondKey = null, string? localKey = null, string? secondLocalKey = null,
        string comparison = ">=", long count = 1) where TRelated : Model, new() where TThrough : Model, new()
    {
        var scope = NewRelationshipScope<TRelated>();
        var relation = new HasManyThroughRelation<TRelated, TThrough>(new T(), connection, firstKey, secondKey,
            localKey, secondLocalKey, transaction, false, scope.Alias, scope.Path, tableQualifier);
        return AddThroughPredicate<TRelated, TThrough, HasManyThroughRelation<TRelated, TThrough>>(relation, configure, comparison, count);
    }

    public ModelQuery<T> WhereDoesntHaveManyThrough<TRelated, TThrough>(Action<HasManyThroughRelation<TRelated, TThrough>>? configure = null,
        string? firstKey = null, string? secondKey = null, string? localKey = null, string? secondLocalKey = null)
        where TRelated : Model, new() where TThrough : Model, new() =>
        WhereHasManyThrough(configure, firstKey, secondKey, localKey, secondLocalKey, "<", 1);

    public ModelQuery<T> WhereHasOneThrough<TRelated, TThrough>(Action<HasOneThroughRelation<TRelated, TThrough>>? configure = null,
        string? firstKey = null, string? secondKey = null, string? localKey = null, string? secondLocalKey = null,
        string comparison = ">=", long count = 1) where TRelated : Model, new() where TThrough : Model, new()
    {
        var scope = NewRelationshipScope<TRelated>();
        var relation = new HasOneThroughRelation<TRelated, TThrough>(new T(), connection, firstKey, secondKey,
            localKey, secondLocalKey, transaction, false, scope.Alias, scope.Path, tableQualifier);
        return AddThroughPredicate<TRelated, TThrough, HasOneThroughRelation<TRelated, TThrough>>(relation, configure, comparison, count);
    }

    public ModelQuery<T> WhereDoesntHaveOneThrough<TRelated, TThrough>(Action<HasOneThroughRelation<TRelated, TThrough>>? configure = null,
        string? firstKey = null, string? secondKey = null, string? localKey = null, string? secondLocalKey = null)
        where TRelated : Model, new() where TThrough : Model, new() =>
        WhereHasOneThrough(configure, firstKey, secondKey, localKey, secondLocalKey, "<", 1);

    private ModelQuery<T> AddThroughPredicate<TRelated, TThrough, TRelation>(TRelation relation, Action<TRelation>? configure,
        string comparison, long count) where TRelated : Model, new() where TThrough : Model, new()
        where TRelation : HasOneOrManyThroughRelation<TRelated, TThrough>
    {
        relation.EventDispatcher = EventDispatcher;
        var beforeCallback = relation.QueryBuilder.WhereClauseCount;
        configure?.Invoke(relation);
        relation.QueryBuilder.GroupWhereClauses(beforeCallback);
        relation.QueryBuilder.WhereColumn(relation.QualifiedFirstKey, Qualify(relation.LocalKey));
        return AddRelationshipPredicate<TRelated>(relation, comparison, count, false);
    }
}
