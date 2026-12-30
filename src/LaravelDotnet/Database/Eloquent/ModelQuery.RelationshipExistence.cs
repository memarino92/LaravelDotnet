namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    private ModelQuery<TRelated> NewRelatedQuery<TRelated>() where TRelated : Model, new()
    {
        var scope = NewRelationshipScope<TRelated>();
        return new(connection, transaction, scope.Alias, scope.Path) { EventDispatcher = EventDispatcher };
    }

    private (string? Alias, string Path) NewRelationshipScope<TRelated>() where TRelated : Model, new()
        => NewRelationshipScope(new TRelated().Table);

    private (string? Alias, string Path) NewRelationshipScope(string relatedTable)
    {
        var path = FormattableString.Invariant($"{scopePath}_{nextRelationshipScope++}");
        var alias = relatedTable == modelTable ? "laravel_" + path : null;
        return (alias, path);
    }

    public ModelQuery<T> WhereHasMany<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddManyExistence(configure, foreignKey, localKey, comparison, count, false);
    public ModelQuery<T> OrWhereHasMany<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddManyExistence(configure, foreignKey, localKey, comparison, count, true);
    public ModelQuery<T> WhereDoesntHaveMany<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null) where TRelated : Model, new() =>
        AddManyExistence(configure, foreignKey, localKey, "<", 1, false);
    public ModelQuery<T> OrWhereDoesntHaveMany<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null) where TRelated : Model, new() =>
        AddManyExistence(configure, foreignKey, localKey, "<", 1, true);
    public ModelQuery<T> WhereHasOne<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        WhereHasMany(configure, foreignKey, localKey, comparison, count);
    public ModelQuery<T> WhereDoesntHaveOne<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null) where TRelated : Model, new() =>
        WhereDoesntHaveMany(configure, foreignKey, localKey);

    private ModelQuery<T> AddManyExistence<TRelated>(Action<ModelQuery<TRelated>>? configure,
        string? foreignKey, string? localKey, string comparison, long count, bool or) where TRelated : Model, new()
    {
        var related = NewRelatedQuery<TRelated>();
        related.ForOneOfMany([foreignKey ?? new T().GetForeignKey()]);
        configure?.Invoke(related);
        related.QueryBuilder.GroupWhereClauses();
        related.QueryBuilder.WhereColumn(related.Qualify(foreignKey ?? new T().GetForeignKey()), Qualify(localKey ?? new T().KeyName));
        return AddRelationshipPredicate(related, comparison, count, or);
    }

    public ModelQuery<T> WhereHasBelongsTo<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? ownerKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddBelongsToExistence(configure, foreignKey, ownerKey, comparison, count, false);
    public ModelQuery<T> OrWhereHasBelongsTo<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? ownerKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddBelongsToExistence(configure, foreignKey, ownerKey, comparison, count, true);
    public ModelQuery<T> WhereDoesntHaveBelongsTo<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? ownerKey = null) where TRelated : Model, new() =>
        AddBelongsToExistence(configure, foreignKey, ownerKey, "<", 1, false);

    private ModelQuery<T> AddBelongsToExistence<TRelated>(Action<ModelQuery<TRelated>>? configure,
        string? foreignKey, string? ownerKey, string comparison, long count, bool or) where TRelated : Model, new()
    {
        var related = NewRelatedQuery<TRelated>();
        configure?.Invoke(related);
        related.QueryBuilder.GroupWhereClauses();
        related.QueryBuilder.WhereColumn(related.Qualify(ownerKey ?? new TRelated().KeyName),
            Qualify(foreignKey ?? new TRelated().GetForeignKey()));
        return AddRelationshipPredicate(related, comparison, count, or);
    }

    private ModelQuery<T> AddRelationshipPredicate<TRelated>(ModelQuery<TRelated> related,
        string comparison, long count, bool or) where TRelated : Model, new()
    {
        related.ApplyScopes();
        if (count == 1 && comparison is ">=" or "<")
        {
            if (comparison == "<")
            {
                if (or) QueryBuilder.OrWhereNotExists(related.QueryBuilder);
                else QueryBuilder.WhereNotExists(related.QueryBuilder);
            }
            else if (or) QueryBuilder.OrWhereExists(related.QueryBuilder);
            else QueryBuilder.WhereExists(related.QueryBuilder);
        }
        else QueryBuilder.WhereRelatedCount(related.QueryBuilder, comparison, count, or);
        return this;
    }

}
