using System.Text.RegularExpressions;

namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    private Dictionary<string, string> queryCasts { get => queryState.queryCasts; set => queryState.queryCasts = value; }
    private HashSet<string> aggregateAliases { get => queryState.aggregateAliases; set => queryState.aggregateAliases = value; }

    public ModelQuery<T> WithCasts(IReadOnlyDictionary<string, string> casts)
    {
        ArgumentNullException.ThrowIfNull(casts);
        foreach (var (key, value) in casts) queryCasts[key] = value;
        return this;
    }

    public ModelQuery<T> WithCount<TRelated>(string name, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string? alias = null) where TRelated : Model, new() =>
        WithAggregate(name, "*", "count", configure, foreignKey, localKey, alias);

    public ModelQuery<T> WithExists<TRelated>(string name, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string? alias = null) where TRelated : Model, new() =>
        WithAggregate(name, "*", "exists", configure, foreignKey, localKey, alias);

    public ModelQuery<T> WithSum<TRelated>(string name, string column, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string? alias = null) where TRelated : Model, new() =>
        WithAggregate(name, column, "sum", configure, foreignKey, localKey, alias);

    public ModelQuery<T> WithAvg<TRelated>(string name, string column, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string? alias = null) where TRelated : Model, new() =>
        WithAggregate(name, column, "avg", configure, foreignKey, localKey, alias);

    public ModelQuery<T> WithMin<TRelated>(string name, string column, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string? alias = null) where TRelated : Model, new() =>
        WithAggregate(name, column, "min", configure, foreignKey, localKey, alias);

    public ModelQuery<T> WithMax<TRelated>(string name, string column, Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string? alias = null) where TRelated : Model, new() =>
        WithAggregate(name, column, "max", configure, foreignKey, localKey, alias);

    public ModelQuery<T> WithAggregate<TRelated>(string name, string column, string function,
        Action<ModelQuery<TRelated>>? configure = null, string? foreignKey = null, string? localKey = null,
        string? alias = null) where TRelated : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(column);
        ArgumentException.ThrowIfNullOrEmpty(function);
        function = function.ToLowerInvariant();
        alias ??= AggregateAlias(name, function, column);
        var related = NewRelatedQuery<TRelated>();
        related.ForOneOfMany([foreignKey ?? new T().GetForeignKey()]);
        configure?.Invoke(related);
        related.QueryBuilder.GroupWhereClauses();
        related.QueryBuilder.WhereColumn(related.Qualify(foreignKey ?? new T().GetForeignKey()), Qualify(localKey ?? new T().KeyName));
        related.ApplyScopes();
        QueryBuilder.AddRelatedAggregate(related.QueryBuilder, alias, function, column == "*" ? "*" : related.Qualify(column));
        aggregateAliases.Add(alias);
        if (function == "exists") queryCasts[alias] = "bool";
        return this;
    }

    private static string AggregateAlias(string name, string function, string column)
    {
        var text = Regex.Replace(name + " " + function + " " + column.ToLowerInvariant(), @"[^\p{L}\p{N}\s_]", "").Trim();
        return Model.SnakeName(Regex.Replace(text, @"\s+", "_"));
    }
}
