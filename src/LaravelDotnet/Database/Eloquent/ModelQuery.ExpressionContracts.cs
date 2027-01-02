namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> Where(ISqlExpression expression, object? value) { QueryBuilder.Where(expression, value); return this; }
    public ModelQuery<T> Where(ISqlExpression expression, string comparison, object? value) { QueryBuilder.Where(expression, comparison, value); return this; }
    public ModelQuery<T> OrWhere(ISqlExpression expression, object? value) { QueryBuilder.OrWhere(expression, value); return this; }
    public ModelQuery<T> OrWhere(ISqlExpression expression, string comparison, object? value) { QueryBuilder.OrWhere(expression, comparison, value); return this; }
    public ModelQuery<T> SelectExpression(ISqlExpression expression, string alias) { QueryBuilder.SelectExpression(expression, alias); return this; }
    public ModelQuery<T> OrderBy(ISqlExpression expression, string direction = "asc") { QueryBuilder.OrderBy(expression, direction); return this; }
    public ModelQuery<T> OrderByDesc(ISqlExpression expression) => OrderBy(expression, "desc");

    public ModelQuery<T> WithAggregate<TRelated>(string name, ISqlExpression expression, string function,
        Action<ModelQuery<TRelated>>? configure = null, string? foreignKey = null, string? localKey = null,
        string? alias = null) where TRelated : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(function);
        var sql = SqlExpressionText.Capture(expression);
        function = function.ToLowerInvariant();
        alias ??= AggregateAlias(name, function, sql);
        var related = NewRelatedQuery<TRelated>();
        related.ForOneOfMany([foreignKey ?? new T().GetForeignKey()]);
        configure?.Invoke(related);
        related.QueryBuilder.GroupWhereClauses();
        related.QueryBuilder.WhereColumn(Qualify(localKey ?? new T().KeyName), related.Qualify(foreignKey ?? new T().GetForeignKey()));
        related.ApplyScopes();
        QueryBuilder.AddRelatedAggregate(related.QueryBuilder, alias, function, new SqlExpression(sql));
        aggregateAliases.Add(alias);
        if (function == "exists") queryCasts[alias] = "bool";
        return this;
    }

    public ModelQuery<T> WithSum<TRelated>(string name, ISqlExpression expression, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string? alias = null) where TRelated : Model, new() =>
        WithAggregate(name, expression, "sum", configure, foreignKey, localKey, alias);

    public ModelQuery<T> WithAvg<TRelated>(string name, ISqlExpression expression, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string? alias = null) where TRelated : Model, new() =>
        WithAggregate(name, expression, "avg", configure, foreignKey, localKey, alias);

    public ModelQuery<T> WithMin<TRelated>(string name, ISqlExpression expression, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string? alias = null) where TRelated : Model, new() =>
        WithAggregate(name, expression, "min", configure, foreignKey, localKey, alias);

    public ModelQuery<T> WithMax<TRelated>(string name, ISqlExpression expression, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string? alias = null) where TRelated : Model, new() =>
        WithAggregate(name, expression, "max", configure, foreignKey, localKey, alias);
}
