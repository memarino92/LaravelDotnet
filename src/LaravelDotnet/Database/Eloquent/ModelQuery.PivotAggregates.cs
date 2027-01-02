namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WithPivotCount<TRelated>(string name, Action<BelongsToManyRelation<TRelated>>? configure = null,
        string? table = null, string? foreignPivotKey = null, string? relatedPivotKey = null,
        string? parentKey = null, string? relatedKey = null, string? alias = null) where TRelated : Model, new() =>
        WithPivotAggregate(name, "*", "count", configure, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, alias);

    public ModelQuery<T> WithPivotExists<TRelated>(string name, Action<BelongsToManyRelation<TRelated>>? configure = null,
        string? table = null, string? foreignPivotKey = null, string? relatedPivotKey = null,
        string? parentKey = null, string? relatedKey = null, string? alias = null) where TRelated : Model, new() =>
        WithPivotAggregate(name, "*", "exists", configure, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, alias);

    public ModelQuery<T> WithPivotAggregate<TRelated>(string name, string column, string function,
        Action<BelongsToManyRelation<TRelated>>? configure = null, string? table = null, string? foreignPivotKey = null,
        string? relatedPivotKey = null, string? parentKey = null, string? relatedKey = null, string? alias = null) where TRelated : Model, new()
    {
        var scope = NewRelationshipScope<TRelated>();
        var relation = BelongsToManyRelation<TRelated>.CreateRelation(new T(), connection, table, foreignPivotKey,
            relatedPivotKey, parentKey, relatedKey, transaction, false, scope.Alias, scope.Path);
        return AddPivotAggregate<TRelated, BelongsToManyRelation<TRelated>>(name, column, function, relation, configure, alias);
    }

    public ModelQuery<T> WithMorphPivotCount<TRelated>(string name, string morphName,
        Action<MorphToManyRelation<TRelated>>? configure = null, bool inverse = false, string? table = null,
        string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null, string? alias = null) where TRelated : Model, new() =>
        WithMorphPivotAggregate(name, morphName, "*", "count", configure, inverse, table, foreignPivotKey,
            relatedPivotKey, parentKey, relatedKey, typeColumn, alias);

    public ModelQuery<T> WithPivotAggregate<TRelated>(string name, SqlExpression expression, string function,
        Action<BelongsToManyRelation<TRelated>>? configure = null, string? table = null, string? foreignPivotKey = null,
        string? relatedPivotKey = null, string? parentKey = null, string? relatedKey = null, string? alias = null) where TRelated : Model, new()
        => WithPivotAggregate<TRelated>(name, (ISqlExpression)expression, function, configure, table, foreignPivotKey, relatedPivotKey, parentKey, relatedKey, alias);

    public ModelQuery<T> WithPivotAggregate<TRelated>(string name, ISqlExpression expression, string function,
        Action<BelongsToManyRelation<TRelated>>? configure = null, string? table = null, string? foreignPivotKey = null,
        string? relatedPivotKey = null, string? parentKey = null, string? relatedKey = null, string? alias = null) where TRelated : Model, new()
    {
        ArgumentNullException.ThrowIfNull(expression);
        var scope = NewRelationshipScope<TRelated>();
        var relation = BelongsToManyRelation<TRelated>.CreateRelation(new T(), connection, table, foreignPivotKey,
            relatedPivotKey, parentKey, relatedKey, transaction, false, scope.Alias, scope.Path);
        return AddPivotAggregate<TRelated, BelongsToManyRelation<TRelated>>(name, expression, function, relation, configure, alias);
    }

    public ModelQuery<T> WithMorphPivotExists<TRelated>(string name, string morphName,
        Action<MorphToManyRelation<TRelated>>? configure = null, bool inverse = false, string? table = null,
        string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null, string? alias = null) where TRelated : Model, new() =>
        WithMorphPivotAggregate(name, morphName, "*", "exists", configure, inverse, table, foreignPivotKey,
            relatedPivotKey, parentKey, relatedKey, typeColumn, alias);

    public ModelQuery<T> WithMorphPivotAggregate<TRelated>(string name, string morphName, string column, string function,
        Action<MorphToManyRelation<TRelated>>? configure = null, bool inverse = false, string? table = null,
        string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null, string? alias = null) where TRelated : Model, new()
    {
        var scope = NewRelationshipScope<TRelated>();
        var relation = MorphToManyRelation<TRelated>.CreateMorphRelation(new T(), connection, morphName, table,
            foreignPivotKey, relatedPivotKey, parentKey, relatedKey, typeColumn, inverse, transaction, false, scope.Alias, scope.Path);
        return AddPivotAggregate<TRelated, MorphToManyRelation<TRelated>>(name, column, function, relation, configure, alias);
    }

    private ModelQuery<T> AddPivotAggregate<TRelated, TRelation>(string name, object column, string function,
        TRelation relation, Action<TRelation>? configure, string? alias) where TRelated : Model, new()
        where TRelation : BelongsToManyRelation<TRelated>
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(column);
        if (column is string text) ArgumentException.ThrowIfNullOrEmpty(text);
        ArgumentException.ThrowIfNullOrEmpty(function);
        function = function.ToLowerInvariant();
        alias ??= AggregateAlias(name, function, column is ISqlExpression raw ? SqlExpressionText.Capture(raw) : (string)column);
        relation.EventDispatcher = EventDispatcher;
        var before = relation.QueryBuilder.WhereClauseCount;
        configure?.Invoke(relation);
        relation.QueryBuilder.GroupWhereClauses(before);
        relation.QueryBuilder.WhereColumn(relation.PivotTable + "." + relation.ForeignPivotKey, Qualify(relation.ParentKey));
        relation.ApplyScopes();
        var argument = column is string key ? key == "*" ? "*" : relation.Qualify(key) : column;
        QueryBuilder.AddRelatedAggregate(relation.QueryBuilder, alias, function, argument);
        aggregateAliases.Add(alias);
        if (function == "exists") queryCasts[alias] = "bool";
        return this;
    }
}
