namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WithThroughCount<TRelated, TThrough>(string name,
        Action<HasManyThroughRelation<TRelated, TThrough>>? configure = null, string? firstKey = null,
        string? secondKey = null, string? localKey = null, string? secondLocalKey = null, string? alias = null)
        where TRelated : Model, new() where TThrough : Model, new() =>
        WithThroughAggregate(name, "*", "count", configure, firstKey, secondKey, localKey, secondLocalKey, alias);

    public ModelQuery<T> WithThroughExists<TRelated, TThrough>(string name,
        Action<HasManyThroughRelation<TRelated, TThrough>>? configure = null, string? firstKey = null,
        string? secondKey = null, string? localKey = null, string? secondLocalKey = null, string? alias = null)
        where TRelated : Model, new() where TThrough : Model, new() =>
        WithThroughAggregate(name, "*", "exists", configure, firstKey, secondKey, localKey, secondLocalKey, alias);

    public ModelQuery<T> WithThroughAggregate<TRelated, TThrough>(string name, string column, string function,
        Action<HasManyThroughRelation<TRelated, TThrough>>? configure = null, string? firstKey = null,
        string? secondKey = null, string? localKey = null, string? secondLocalKey = null, string? alias = null)
        where TRelated : Model, new() where TThrough : Model, new() =>
        AddThroughAggregate(name, column, function, configure, firstKey, secondKey, localKey, secondLocalKey, alias);

    public ModelQuery<T> WithThroughAggregate<TRelated, TThrough>(string name, SqlExpression expression, string function,
        Action<HasManyThroughRelation<TRelated, TThrough>>? configure = null, string? firstKey = null,
        string? secondKey = null, string? localKey = null, string? secondLocalKey = null, string? alias = null)
        where TRelated : Model, new() where TThrough : Model, new() =>
        AddThroughAggregate(name, expression, function, configure, firstKey, secondKey, localKey, secondLocalKey, alias);

    public ModelQuery<T> WithThroughAggregate<TRelated, TThrough>(string name, ISqlExpression expression, string function,
        Action<HasManyThroughRelation<TRelated, TThrough>>? configure = null, string? firstKey = null,
        string? secondKey = null, string? localKey = null, string? secondLocalKey = null, string? alias = null)
        where TRelated : Model, new() where TThrough : Model, new() =>
        AddThroughAggregate(name, expression, function, configure, firstKey, secondKey, localKey, secondLocalKey, alias);

    private ModelQuery<T> AddThroughAggregate<TRelated, TThrough>(string name, object column, string function,
        Action<HasManyThroughRelation<TRelated, TThrough>>? configure, string? firstKey, string? secondKey,
        string? localKey, string? secondLocalKey, string? alias) where TRelated : Model, new() where TThrough : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(column);
        if (column is string text) ArgumentException.ThrowIfNullOrEmpty(text);
        ArgumentException.ThrowIfNullOrEmpty(function);
        function = function.ToLowerInvariant();
        alias ??= AggregateAlias(name, function, column is ISqlExpression raw ? SqlExpressionText.Capture(raw) : (string)column);
        var scope = NewRelationshipScope<TRelated>();
        var relation = new HasManyThroughRelation<TRelated, TThrough>(new T(), connection, firstKey, secondKey,
            localKey, secondLocalKey, transaction, false, scope.Alias, scope.Path, tableQualifier)
            { EventDispatcher = EventDispatcher };
        var before = relation.QueryBuilder.WhereClauseCount;
        configure?.Invoke(relation);
        relation.QueryBuilder.GroupWhereClauses(before);
        relation.QueryBuilder.WhereColumn(relation.QualifiedFirstKey, Qualify(relation.LocalKey));
        relation.ApplyScopes();
        var argument = column is string key ? key == "*" ? "*" : relation.Qualify(key) : column;
        QueryBuilder.AddRelatedAggregate(relation.QueryBuilder, alias, function, argument);
        aggregateAliases.Add(alias);
        if (function == "exists") queryCasts[alias] = "bool";
        return this;
    }
}
