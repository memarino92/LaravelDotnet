namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public bool IsOneOfMany => queryState.IsOneOfMany;
    public string? OneOfManyAlias => queryState.OneOfManyAlias;

    internal ModelQuery<T> ForOneOfMany(string[] groups)
    { queryState.OneOfManyGroups = groups.ToArray(); return this; }

    protected virtual IReadOnlyList<string> GetOneOfManyGroups() => queryState.OneOfManyGroups
        ?? throw new InvalidOperationException("One-of-many selection requires a child relationship or a configured child-query callback.");

    protected virtual ModelQuery<T> NewOneOfManyCandidate() => new(connection, transaction);

    protected virtual string QualifyOneOfManyGroup(ModelQuery<T> query, string group) => query.Qualify(group);

    public virtual ModelQuery<T> OfMany(string? column = null, string aggregate = "max",
        Action<ModelQuery<T>>? configure = null, string? relation = null)
    {
        var key = new T().KeyName;
        return OfMany(new Dictionary<string, string> { [column ?? key] = aggregate, [key] = aggregate }, configure, relation);
    }

    public virtual ModelQuery<T> OfMany(IReadOnlyDictionary<string, string> columns,
        Action<ModelQuery<T>>? configure = null, string? relation = null)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var groups = GetOneOfManyGroups().ToArray();
        var aggregates = new Dictionary<string, string>(columns, StringComparer.Ordinal);
        aggregates.TryAdd(new T().KeyName, "max");
        foreach (var (column, aggregate) in aggregates)
        {
            ArgumentException.ThrowIfNullOrEmpty(column);
            if (!string.Equals(aggregate, "min", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(aggregate, "max", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("One-of-many aggregates must be MIN or MAX.", nameof(columns));
        }
        if (relation is not null) ArgumentException.ThrowIfNullOrEmpty(relation);
        var alias = relation ?? FormattableString.Invariant($"{modelTable}_of_many_{scopePath}_{nextRelationshipScope++}");
        ModelQuery<T>? previous = null;
        var priorColumns = new List<string>();
        foreach (var (column, aggregate) in aggregates)
        {
            var candidate = NewOneOfManyCandidate();
            candidate.QueryBuilder.Select(Array.Empty<string>());
            if (softDeleteScopeRemoved) candidate.WithTrashed();
            candidate.QueryBuilder.SelectRaw($"{aggregate.ToLowerInvariant()}({SqliteQueryBuilder.Wrap(candidate.Qualify(column))}) as {SqliteQueryBuilder.Wrap(AggregateAlias(column))}");
            foreach (var prior in priorColumns)
                candidate.QueryBuilder.SelectRaw($"min({SqliteQueryBuilder.Wrap(candidate.Qualify(prior))}) as {SqliteQueryBuilder.Wrap(AggregateAlias(prior))}");
            foreach (var group in groups)
                candidate.QueryBuilder.AddSelect(QualifyOneOfManyGroup(candidate, group)).GroupBy(QualifyOneOfManyGroup(candidate, group));
            if (previous is not null) JoinAggregates(candidate, previous, priorColumns);
            configure?.Invoke(candidate);
            candidate.ApplySubqueryScopes();
            previous = candidate;
            priorColumns.Insert(0, column);
        }
        JoinAggregates(this, previous!, priorColumns);
        QueryBuilder.QualifyDefaultSelection(tableQualifier);
        queryState.IsOneOfMany = true;
        queryState.OneOfManyAlias = alias;
        return this;

        void JoinAggregates(ModelQuery<T> target, ModelQuery<T> subquery, IReadOnlyList<string> selected)
        {
            target.QueryBuilder.JoinSub(subquery.QueryBuilder, alias, join =>
            {
                foreach (var selectedColumn in selected)
                    join.On(alias + "." + AggregateAlias(selectedColumn), target.Qualify(selectedColumn));
                foreach (var group in groups)
                    join.On(alias + "." + LastSegment(group), QualifyOneOfManyGroup(target, group));
            });
        }
    }

    public virtual ModelQuery<T> LatestOfMany(string? column = null, string? relation = null) =>
        LatestOfMany([column ?? new T().KeyName], relation);

    public virtual ModelQuery<T> LatestOfMany(IEnumerable<string> columns, string? relation = null) =>
        OfMany(AggregateColumns(columns, "max"), relation: relation);

    public virtual ModelQuery<T> OldestOfMany(string? column = null, string? relation = null) =>
        OldestOfMany([column ?? new T().KeyName], relation);

    public virtual ModelQuery<T> OldestOfMany(IEnumerable<string> columns, string? relation = null) =>
        OfMany(AggregateColumns(columns, "min"), relation: relation);

    private static Dictionary<string, string> AggregateColumns(IEnumerable<string> columns, string aggregate)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in columns) result[column] = aggregate;
        return result;
    }
    private static string LastSegment(string column) => column[(column.LastIndexOf('.') + 1)..];
    private static string AggregateAlias(string column) => LastSegment(column) + "_aggregate";
}
