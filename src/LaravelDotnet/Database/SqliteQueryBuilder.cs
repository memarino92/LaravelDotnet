using System.Data.Common;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    private string? table;
    private string from;
    private string tableQualifier;
    private readonly List<object?> fromValues = [];
    internal bool HasSubquerySource { get; private set; }
    private readonly List<string> joins = [];
    internal bool HasJoins => joins.Count > 0;
    private int nextJoinScope;
    private List<string>? columns;
    private readonly List<object?> selectValues = [];
    private readonly List<string> groups = [];
    private readonly List<object?> groupValues = [];
    private readonly List<string> havings = [];
    private readonly List<object?> havingValues = [];
    private readonly int havingBindingOffset;
    private int whereBindingOffset;

    public SqliteQueryBuilder(string table) : this(table, withoutFrom: false) { }
    public SqliteQueryBuilder() : this(null, withoutFrom: true) { }
    private SqliteQueryBuilder(string? table, bool withoutFrom)
    {
        this.table = table;
        from = withoutFrom ? "" : Wrap(table!);
        tableQualifier = withoutFrom ? "" : Quote(GetTableName(table!));
    }
    private SqliteQueryBuilder(string? table, int havingBindingOffset) : this(table, withoutFrom: table is null)
    {
        this.havingBindingOffset = havingBindingOffset;
    }
    private readonly List<string> predicates = [];
    private readonly List<(string Name, object Value)> bindings = [];
    private readonly List<(string Column, string Sql)> orders = [];
    private readonly List<object?> orderValues = [];
    private bool distinct;
    private long? limit;
    private long? offset;
    private (long Count, string Column)? groupLimit;

    /// <summary>Copy this query so subsequent changes are independent.</summary>
    public SqliteQueryBuilder Clone()
    {
        var clone = new SqliteQueryBuilder(table, havingBindingOffset)
        {
            nextJoinScope = nextJoinScope,
            columns = columns is null ? null : new(columns),
            whereBindingOffset = whereBindingOffset,
            distinct = distinct,
            limit = limit,
            offset = offset,
            groupLimit = groupLimit
        };
        clone.beforeQueryCallbacks.AddRange(beforeQueryCallbacks);
        clone.from = from;
        clone.tableQualifier = tableQualifier;
        clone.HasSubquerySource = HasSubquerySource;
        clone.fromValues.AddRange(fromValues.Select(CloneBinding));
        clone.joins.AddRange(joins);
        clone.selectValues.AddRange(selectValues.Select(CloneBinding));
        clone.groups.AddRange(groups);
        clone.groupValues.AddRange(groupValues.Select(CloneBinding));
        clone.havings.AddRange(havings);
        clone.havingValues.AddRange(havingValues.Select(CloneBinding));
        clone.predicates.AddRange(predicates);
        clone.bindings.AddRange(bindings.Select(binding => (binding.Name, CloneBinding(binding.Value)!)));
        clone.orders.AddRange(orders);
        clone.orderValues.AddRange(orderValues.Select(CloneBinding));
        clone.unions.AddRange(unions.Select(union => (union.Query.Clone(), union.All)));
        clone.unionOrders.AddRange(unionOrders);
        clone.unionOrderValues.AddRange(unionOrderValues.Select(CloneBinding));
        clone.unionLimit = unionLimit;
        clone.unionOffset = unionOffset;
        foreach (var scope in modelScopes) clone.modelScopes.Add(scope.Key, scope.Value);
        return clone;
    }

    private static object? CloneBinding(object? value) => value is byte[] bytes ? bytes.ToArray() : value;

    /// <summary>Replaces the query source with a table and optional alias.</summary>
    public SqliteQueryBuilder From(string table, string? alias = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        if (alias is not null) ArgumentException.ThrowIfNullOrEmpty(alias);
        var source = alias is null ? table : table + " as " + alias;
        var wrapped = Wrap(source);
        var qualifier = Quote(GetTableName(source));
        this.table = source;
        from = wrapped;
        tableQualifier = qualifier;
        fromValues.Clear();
        HasSubquerySource = false;
        return this;
    }

    /// <summary>Replaces the source with an independently bound subquery snapshot.</summary>
    public SqliteQueryBuilder FromSub(SqliteQueryBuilder query, string alias)
    {
        ArgumentNullException.ThrowIfNull(query); ArgumentException.ThrowIfNullOrEmpty(alias);
        var snapshot = query.Clone();
        fromValues.Clear();
        var sql = ImportSubquery(snapshot, snapshot.ToSql(), value =>
        {
            var name = FormattableString.Invariant($"@f{fromValues.Count}");
            fromValues.Add(value);
            return name;
        });
        from = "(" + sql + ") as " + Quote(alias);
        tableQualifier = Quote(alias);
        HasSubquerySource = true;
        return this;
    }

    public SqliteQueryBuilder Select() => Select("*");
    public SqliteQueryBuilder Select(params string[] columns)
    {
        Array.ForEach(columns, column => ArgumentException.ThrowIfNullOrEmpty(column));
        this.columns = columns.Select(Wrap).ToList();
        selectValues.Clear();
        return this;
    }

    public SqliteQueryBuilder AddSelect(params string[] columns)
    {
        Array.ForEach(columns, column => ArgumentException.ThrowIfNullOrEmpty(column));
        foreach (var column in columns.Select(Wrap))
        {
            this.columns ??= [];
            if (!this.columns.Contains(column))
            {
                this.columns.Add(column);
            }
        }
        return this;
    }

    public SqliteQueryBuilder SelectRaw(string sql, params object?[] values)
    {
        var expression = BindRaw(sql, values, value =>
        {
            var name = FormattableString.Invariant($"@s{selectValues.Count}");
            selectValues.Add(value);
            return name;
        });
        columns ??= [];
        columns.Add(expression);
        return this;
    }

    public SqliteQueryBuilder Distinct()
    {
        distinct = true;
        return this;
    }

    public SqliteQueryBuilder SelectSub(SqliteQueryBuilder query, string alias)
    {
        ArgumentNullException.ThrowIfNull(query);
        return AddSubqueryProjection(query, alias, "(" + query.ToSql() + ")");
    }

    internal void AddRelatedAggregate(SqliteQueryBuilder query, string alias, string function, object column)
    {
        if (function is not ("count" or "exists" or "sum" or "avg" or "min" or "max"))
            throw new ArgumentException("Unsupported relationship aggregate.", nameof(function));
        columns ??= [tableQualifier + ".*"];
        var argument = column is ISqlExpression expression ? SqlExpressionText.Capture(expression) : column is string name
            ? name == "*" ? "*" : Wrap(name) : throw new ArgumentException("Expected a column or SQL expression.", nameof(column));
        query.ApplyBeforeQueryCallbacks();
        var sql = function == "exists" ? "exists (" + query.CompileSelect("1", false) + ")"
            : "(" + query.CompileSelect(function + "(" + argument + ")", false) + ")";
        AddSubqueryProjection(query, alias, sql);
    }

    private SqliteQueryBuilder AddSubqueryProjection(SqliteQueryBuilder query, string alias, string sql)
    {
        ArgumentException.ThrowIfNullOrEmpty(alias);
        var expression = ImportSubquery(query, sql, value =>
        {
            var name = FormattableString.Invariant($"@s{selectValues.Count}");
            selectValues.Add(value);
            return name;
        });
        columns ??= [];
        columns.Add(expression + " as " + Quote(alias));
        return this;
    }

    internal SqliteQueryBuilder AggregateLoadingQuery(string key, IReadOnlyCollection<string> aliases)
    {
        var query = new SqliteQueryBuilder(table, 0).Select(key);
        foreach (var alias in aliases)
        {
            var suffix = " as " + Quote(alias);
            var projection = columns?.LastOrDefault(column => column.EndsWith(suffix, StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"Aggregate projection [{alias}] was removed. Add aggregates after selecting parent columns.");
            query.AddSubqueryProjection(this, alias, projection[..^suffix.Length]);
        }
        return query;
    }

    public string ToSql()
    {
        ApplyBeforeQueryCallbacks();
        return CompileProjection(columns);
    }

    private string CompileProjection(IEnumerable<string>? selected)
    {
        var sql = CompileBaseProjection(selected);
        return HasUnions ? CompileUnions(sql) : sql;
    }

    private string CompileBaseProjection(IEnumerable<string>? selected)
    {
        var projection = selected is null ? "*" : string.Join(", ", selected);
        if (groupLimit is { } grouped)
        {
            var ordering = orders.Count == 0 ? "" : " order by " + string.Join(", ", orders.Select(order => order.Sql));
            var row = "row_number() over (partition by " + Wrap(grouped.Column) + ordering + ") as \"laravel_row\"";
            var inner = CompileSelect((distinct ? "distinct " : "") + projection + ", " + row, false, includeOffset: false);
            var upper = (decimal)grouped.Count + (offset ?? 0);
            var sql = FormattableString.Invariant($"select * from ({inner}) as \"laravel_table\" where \"laravel_row\" <= {upper}");
            if (offset is > 0) sql += FormattableString.Invariant($" and \"laravel_row\" > {offset.Value}");
            return sql + " order by \"laravel_row\"";
        }
        return CompileSelect((distinct ? "distinct " : "") + projection, includeOrdering: true);
    }

    private string CompileSelect(string projection, bool includeOrdering, bool includePagination = true, bool includeOffset = true)
    {
        var ordering = includeOrdering && orders.Count > 0 ? " order by " + string.Join(", ", orders.Select(order => order.Sql)) : "";
        var grouping = groups.Count == 0 ? "" : " group by " + string.Join(", ", groups);
        var joined = joins.Count == 0 ? "" : " " + string.Join(" ", joins);
        var having = havings.Count == 0 ? "" : " having " + string.Join(" ", havings);
        var sql = $"select {projection}" + (from.Length == 0 ? "" : $" from {from}") + $"{joined}{CompileFilter()}{grouping}{having}{ordering}";
        if (includePagination && (limit.HasValue || (includeOffset && offset.HasValue)))
            sql += FormattableString.Invariant($" limit {limit ?? -1}");
        if (includePagination && includeOffset && offset.HasValue)
            sql += FormattableString.Invariant($" offset {offset.Value}");
        return sql;
    }

    private readonly Dictionary<string, string> modelScopes = new(StringComparer.Ordinal);
    internal void ClearModelScopes() => modelScopes.Clear();

    internal void SetModelNullScope(string? column, bool notNull = false, string scopeName = "model")
    {
        if (column is null) modelScopes.Remove(scopeName);
        else modelScopes[scopeName] = Wrap(column) + (notNull ? " is not null" : " is null");
    }

    private string CompileFilter()
    {
        var filter = string.Join(" ", predicates);
        if (modelScopes.Count > 0)
        {
            var scopes = string.Join(" and ", modelScopes.Values);
            filter = filter.Length == 0 ? scopes : "(" + filter + ") and " + scopes;
        }
        return filter.Length == 0 ? "" : " where " + filter;
    }

    internal void QualifySimpleSelection(string table)
    {
        if (columns is null) return;
        var qualifier = Wrap(table) + ".";
        const string identifier = "\"(?:\"\"|[^\"])*\"";
        for (var i = 0; i < columns.Count; i++)
            if (columns[i] == "*" || Regex.IsMatch(columns[i], "^" + identifier + "(?: as " + identifier + ")?$", RegexOptions.IgnoreCase))
                columns[i] = qualifier + columns[i];
    }

    internal void QualifyDefaultSelection(string table)
    {
        if (columns is null || columns is ["*"]) Select(table + ".*");
    }

    internal void ClearJoins()
    {
        joins.Clear();
        bindings.RemoveAll(binding => binding.Name.StartsWith("@j", StringComparison.Ordinal));
    }

    public SqliteQueryBuilder JoinSub(SqliteQueryBuilder query, string alias, string first, string second) =>
        JoinSub(query, alias, first, "=", second);

    public SqliteQueryBuilder JoinSub(SqliteQueryBuilder query, string alias, string first, string comparison, string second) =>
        JoinSub(query, alias, join => join.On(first, comparison, second));

    public SqliteQueryBuilder JoinSub(SqliteQueryBuilder query, string alias, Action<SqliteJoinClause> configure) =>
        AddSubqueryJoin("inner", query, alias, configure);

    public SqliteQueryBuilder LeftJoinSub(SqliteQueryBuilder query, string alias, string first, string second) =>
        LeftJoinSub(query, alias, first, "=", second);

    public SqliteQueryBuilder LeftJoinSub(SqliteQueryBuilder query, string alias, string first, string comparison, string second) =>
        LeftJoinSub(query, alias, join => join.On(first, comparison, second));

    public SqliteQueryBuilder LeftJoinSub(SqliteQueryBuilder query, string alias, Action<SqliteJoinClause> configure) =>
        AddSubqueryJoin("left", query, alias, configure);

    public SqliteQueryBuilder RightJoinSub(SqliteQueryBuilder query, string alias, string first, string second) =>
        RightJoinSub(query, alias, first, "=", second);

    public SqliteQueryBuilder RightJoinSub(SqliteQueryBuilder query, string alias, string first, string comparison, string second) =>
        RightJoinSub(query, alias, join => join.On(first, comparison, second));

    public SqliteQueryBuilder RightJoinSub(SqliteQueryBuilder query, string alias, Action<SqliteJoinClause> configure) =>
        AddSubqueryJoin("right", query, alias, configure);

    public SqliteQueryBuilder CrossJoinSub(SqliteQueryBuilder query, string alias) =>
        AddSubqueryJoin("cross", query, alias, null);

    private SqliteQueryBuilder AddSubqueryJoin(string kind, SqliteQueryBuilder query, string alias, Action<SqliteJoinClause>? configure)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrEmpty(alias);
        if (kind != "cross") ArgumentNullException.ThrowIfNull(configure);
        var scope = nextJoinScope++;
        var clause = new SqliteJoinClause(scope);
        var imported = 0;
        var sourceBindings = new List<(string Name, object Value)>();
        var sql = ImportSubquery(query, query.ToSql(), value =>
        {
            var name = FormattableString.Invariant($"@j{scope}_sub{imported++}");
            sourceBindings.Add((name, value ?? DBNull.Value));
            return name;
        });
        configure?.Invoke(clause);
        var source = $"({sql}) as {Wrap(alias)}";
        joins.Add($"{kind} join {clause.CompileTable(source)}{clause.Compile()}");
        bindings.AddRange(sourceBindings);
        bindings.AddRange(clause.Bindings);
        return this;
    }

    public SqliteQueryBuilder Join(string table, string first, string second) => Join(table, first, "=", second);

    public SqliteQueryBuilder Join(string table, string first, string comparison, string second) =>
        AddJoin("inner", table, new(first, comparison, second));

    public SqliteQueryBuilder LeftJoin(string table, string first, string second) => LeftJoin(table, first, "=", second);

    public SqliteQueryBuilder LeftJoin(string table, string first, string comparison, string second) =>
        AddJoin("left", table, new(first, comparison, second));

    public SqliteQueryBuilder Join(string table, Action<SqliteJoinClause> configure) =>
        AddConfiguredJoin("inner", table, configure);

    public SqliteQueryBuilder LeftJoin(string table, Action<SqliteJoinClause> configure) =>
        AddConfiguredJoin("left", table, configure);

    private SqliteQueryBuilder AddConfiguredJoin(string kind, string table, Action<SqliteJoinClause> configure)
    {
        var clause = new SqliteJoinClause(nextJoinScope++);
        configure(clause);
        joins.Add($"{kind} join {clause.CompileTable(Wrap(table))}{clause.Compile()}");
        bindings.AddRange(clause.Bindings);
        return this;
    }

    public SqliteQueryBuilder JoinWhere(string table, string column, string comparison, object? value) =>
        Join(table, join => join.Where(column, comparison, value));

    public SqliteQueryBuilder LeftJoinWhere(string table, string column, string comparison, object? value) =>
        LeftJoin(table, join => join.Where(column, comparison, value));

    public SqliteQueryBuilder RightJoinWhere(string table, string column, string comparison, object? value) =>
        RightJoin(table, join => join.Where(column, comparison, value));

    public SqliteQueryBuilder CrossJoin(string table)
    {
        joins.Add($"cross join {Wrap(table)}");
        return this;
    }

    public SqliteQueryBuilder CrossJoin(string table, string first, string comparison, string second) =>
        AddJoin("cross", table, new(first, comparison, second));

    public SqliteQueryBuilder CrossJoin(string table, Action<SqliteJoinClause> configure) =>
        AddConfiguredJoin("cross", table, configure);

    public SqliteQueryBuilder RightJoin(string table, string first, string second) =>
        RightJoin(table, first, "=", second);

    public SqliteQueryBuilder RightJoin(string table, string first, string comparison, string second) =>
        AddJoin("right", table, new(first, comparison, second));

    public SqliteQueryBuilder RightJoin(string table, Action<SqliteJoinClause> configure) =>
        AddConfiguredJoin("right", table, configure);

    private SqliteQueryBuilder AddJoin(string kind, string table, ColumnComparison condition)
    {
        joins.Add($"{kind} join {Wrap(table)} on {CompileColumnComparison(condition)}");
        return this;
    }

    private static string GetTableName(string table)
    {
        var alias = table.IndexOf(" as ", StringComparison.OrdinalIgnoreCase);
        return alias < 0 ? table[(table.LastIndexOf('.') + 1)..] : table[(alias + 4)..];
    }

    public SqliteQueryBuilder WhereColumn(string first, string second) => WhereColumn(first, "=", second);

    public SqliteQueryBuilder Where(string column, object? value) => Where(column, "=", value);

    public SqliteQueryBuilder Where(ISqlConditionExpression condition) => AddConditionExpression("and", condition);

    public SqliteQueryBuilder OrWhere(ISqlConditionExpression condition) => AddConditionExpression("or", condition);

    private SqliteQueryBuilder AddConditionExpression(string conjunction, ISqlConditionExpression condition, bool negate = false)
    {
        var sql = CaptureConditionExpression(condition);
        AddPredicate(conjunction, negate ? "not " + sql : sql);
        return this;
    }

    private static string CaptureConditionExpression(ISqlConditionExpression condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var sql = condition.Sql;
        ArgumentException.ThrowIfNullOrEmpty(sql);
        return sql;
    }

    public SqliteQueryBuilder Where(string column, string comparison, object? value) =>
        AddValueComparison("and", column, comparison, value);

    public SqliteQueryBuilder OrWhere(string column, object? value) => OrWhere(column, "=", value);

    public SqliteQueryBuilder OrWhere(string column, string comparison, object? value) =>
        AddValueComparison("or", column, comparison, value);

    public SqliteQueryBuilder WhereNot(string column, object? value) => WhereNot(column, "=", value);

    public SqliteQueryBuilder WhereNot(string column, string comparison, object? value) =>
        AddValueComparison("and", column, comparison, value, negate: true);

    public SqliteQueryBuilder OrWhereNot(string column, object? value) => OrWhereNot(column, "=", value);

    public SqliteQueryBuilder OrWhereNot(string column, string comparison, object? value) =>
        AddValueComparison("or", column, comparison, value, negate: true);

    private SqliteQueryBuilder AddValueComparison(string conjunction, string column, string comparison, object? value, bool negate = false)
    {
        if (comparison != "<=>") ValidateComparison(comparison);
        value = PrepareScalarValue(value);
        var predicate = CompileValueComparison(column, comparison, value, Bind);
        AddPredicate(conjunction, negate ? "not " + predicate : predicate);
        return this;
    }

    internal static string CompileValueComparison(string column, string comparison, object? value, Func<object?, string> bind)
        => CompileSqlComparison(Wrap(column), comparison, value, bind, column.Contains("->", StringComparison.Ordinal));

    internal static string CompileSqlComparison(string identifier, string comparison, object? value, Func<object?, string> bind, bool jsonSelector = false)
    {
        if (comparison != "<=>") ValidateComparisonOperand(comparison, value);
        if (value is null or DBNull)
        {
            var condition = comparison switch
            {
                "=" or "==" or "<=>" => "is null",
                "!=" or "<>" => "is not null",
                _ => throw new ArgumentException("A null value requires an equality or inequality comparison.", nameof(comparison))
            };
            return $"{identifier} {condition}";
        }
        var sqlOperator = comparison == "<=>" ? "is" : comparison;
        if (value is bool flag && jsonSelector) return $"{identifier} {sqlOperator} {(flag ? "true" : "false")}";
        return $"{identifier} {sqlOperator} {bind(value)}";
    }

    public SqliteQueryBuilder WhereNullSafeEquals(string column, object? value) =>
        AddNullSafeEquality("and", column, value);

    public SqliteQueryBuilder OrWhereNullSafeEquals(string column, object? value) =>
        AddNullSafeEquality("or", column, value);

    private SqliteQueryBuilder AddNullSafeEquality(string conjunction, string column, object? value)
    {
        AddPredicate(conjunction, $"{Wrap(column)} is {Bind(value)}");
        return this;
    }

    public SqliteQueryBuilder WhereAll(IEnumerable<string> columns, object? value) => WhereAll(columns, "=", value);
    public SqliteQueryBuilder WhereAll(IEnumerable<string> columns, string comparison, object? value) =>
        AddMultiColumnWhere(columns, comparison, value, "and", false);
    public SqliteQueryBuilder WhereAny(IEnumerable<string> columns, object? value) => WhereAny(columns, "=", value);
    public SqliteQueryBuilder WhereAny(IEnumerable<string> columns, string comparison, object? value) =>
        AddMultiColumnWhere(columns, comparison, value, "or", false);
    public SqliteQueryBuilder WhereNone(IEnumerable<string> columns, object? value) => WhereNone(columns, "=", value);
    public SqliteQueryBuilder WhereNone(IEnumerable<string> columns, string comparison, object? value) =>
        AddMultiColumnWhere(columns, comparison, value, "or", true);

    public SqliteQueryBuilder OrWhereAll(IEnumerable<string> columns, object? value) => OrWhereAll(columns, "=", value);
    public SqliteQueryBuilder OrWhereAll(IEnumerable<string> columns, string comparison, object? value) =>
        AddMultiColumnWhere(columns, comparison, value, "and", false, "or");
    public SqliteQueryBuilder OrWhereAny(IEnumerable<string> columns, object? value) => OrWhereAny(columns, "=", value);
    public SqliteQueryBuilder OrWhereAny(IEnumerable<string> columns, string comparison, object? value) =>
        AddMultiColumnWhere(columns, comparison, value, "or", false, "or");
    public SqliteQueryBuilder OrWhereNone(IEnumerable<string> columns, object? value) => OrWhereNone(columns, "=", value);
    public SqliteQueryBuilder OrWhereNone(IEnumerable<string> columns, string comparison, object? value) =>
        AddMultiColumnWhere(columns, comparison, value, "or", true, "or");

    private SqliteQueryBuilder AddMultiColumnWhere(IEnumerable<string> columns, string comparison, object? value, string conjunction, bool negate, string outerConjunction = "and")
    {
        ArgumentNullException.ThrowIfNull(columns);
        return AddNestedWhere(outerConjunction, group =>
        {
            foreach (var column in columns)
                group.AddValueComparison(conjunction, column, comparison, value);
        }, negate);
    }

    public SqliteQueryBuilder WhereAll(IEnumerable<Action<SqliteQueryBuilder>> conditions) => AddCallbackGroup(conditions, "and", false);
    public SqliteQueryBuilder WhereAny(IEnumerable<Action<SqliteQueryBuilder>> conditions) => AddCallbackGroup(conditions, "or", false);
    public SqliteQueryBuilder WhereNone(IEnumerable<Action<SqliteQueryBuilder>> conditions) => AddCallbackGroup(conditions, "or", true);

    public SqliteQueryBuilder OrWhereAll(IEnumerable<Action<SqliteQueryBuilder>> conditions) => AddCallbackGroup(conditions, "and", false, "or");
    public SqliteQueryBuilder OrWhereAny(IEnumerable<Action<SqliteQueryBuilder>> conditions) => AddCallbackGroup(conditions, "or", false, "or");
    public SqliteQueryBuilder OrWhereNone(IEnumerable<Action<SqliteQueryBuilder>> conditions) => AddCallbackGroup(conditions, "or", true, "or");

    private SqliteQueryBuilder AddCallbackGroup(IEnumerable<Action<SqliteQueryBuilder>> conditions, string conjunction, bool negate, string outerConjunction = "and")
    {
        ArgumentNullException.ThrowIfNull(conditions);
        return AddNestedWhere(outerConjunction, group =>
        {
            foreach (var condition in conditions)
                group.AddNestedWhere(conjunction, condition);
        }, negate);
    }

    public SqliteQueryBuilder Where(IEnumerable<ValueComparison> conditions) => AddValueGroup("and", conditions);

    public SqliteQueryBuilder OrWhere(IEnumerable<ValueComparison> conditions) => AddValueGroup("or", conditions);

    public SqliteQueryBuilder WhereNot(IEnumerable<ValueComparison> conditions) => AddValueGroup("and", conditions, true);

    public SqliteQueryBuilder OrWhereNot(IEnumerable<ValueComparison> conditions) => AddValueGroup("or", conditions, true);

    public SqliteQueryBuilder Where(IReadOnlyDictionary<string, object?> conditions) => Where(ToComparisons(conditions));

    public SqliteQueryBuilder OrWhere(IReadOnlyDictionary<string, object?> conditions) => OrWhere(ToComparisons(conditions));

    public SqliteQueryBuilder WhereNot(IReadOnlyDictionary<string, object?> conditions) => WhereNot(ToComparisons(conditions));

    public SqliteQueryBuilder OrWhereNot(IReadOnlyDictionary<string, object?> conditions) => OrWhereNot(ToComparisons(conditions));

    private static IEnumerable<ValueComparison> ToComparisons(IReadOnlyDictionary<string, object?> conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        return conditions.Select(pair => new ValueComparison(pair.Key, pair.Value));
    }

    private SqliteQueryBuilder AddValueGroup(string conjunction, IEnumerable<ValueComparison> conditions, bool negate = false)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        return AddNestedWhere(conjunction, group =>
        {
            foreach (var condition in conditions)
                group.AddValueComparison(conjunction, condition.Column, condition.Operator, condition.Value);
        }, negate);
    }

    public SqliteQueryBuilder Where(Action<SqliteQueryBuilder> configure) => AddNestedWhere("and", configure);

    public SqliteQueryBuilder OrWhere(Action<SqliteQueryBuilder> configure) => AddNestedWhere("or", configure);

    public SqliteQueryBuilder WhereNot(Action<SqliteQueryBuilder> configure) =>
        AddNestedWhere("and", configure, true);

    public SqliteQueryBuilder OrWhereNot(Action<SqliteQueryBuilder> configure) =>
        AddNestedWhere("or", configure, true);

    private SqliteQueryBuilder AddNestedWhere(string conjunction, Action<SqliteQueryBuilder> configure, bool negate = false)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var nested = new SqliteQueryBuilder(table, 0)
        {
            whereBindingOffset = whereBindingOffset + bindings.Count
        };
        configure(nested);
        if (nested.predicates.Count == 0) return this;
        bindings.AddRange(nested.bindings);
        var predicate = $"({string.Join(" ", nested.predicates)})";
        AddPredicate(conjunction, negate ? "not " + predicate : predicate);
        return this;
    }

    public SqliteQueryBuilder WhereRowValues(IEnumerable<string> columns, string comparison, IEnumerable<object?> values) =>
        AddRowValues("and", columns, comparison, values);

    public SqliteQueryBuilder OrWhereRowValues(IEnumerable<string> columns, string comparison, IEnumerable<object?> values) =>
        AddRowValues("or", columns, comparison, values);

    private SqliteQueryBuilder AddRowValues(string conjunction, IEnumerable<object> columns, string comparison, IEnumerable<object?> values)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(values);
        ValidateComparison(comparison);
        var identifiers = columns.Select(WrapRangeOperand).ToArray();
        var items = values.Select(value => value is ISqlExpression expression ? new SqlExpression(SqlExpressionText.Capture(expression)) : value).ToArray();
        if (identifiers.Length == 0 || identifiers.Length != items.Length)
            throw new ArgumentException("The number of columns must match the number of values and be positive.", nameof(values));
        var parameters = items.Select(Bind).ToArray();
        AddPredicate(conjunction, $"({string.Join(", ", identifiers)}) {comparison} ({string.Join(", ", parameters)})");
        return this;
    }

    public SqliteQueryBuilder WhereExists(SqliteQueryBuilder query) => AddExists("and", query, false);
    public SqliteQueryBuilder OrWhereExists(SqliteQueryBuilder query) => AddExists("or", query, false);
    public SqliteQueryBuilder WhereNotExists(SqliteQueryBuilder query) => AddExists("and", query, true);
    public SqliteQueryBuilder OrWhereNotExists(SqliteQueryBuilder query) => AddExists("or", query, true);

    private SqliteQueryBuilder AddExists(string conjunction, SqliteQueryBuilder query, bool negate)
    {
        ArgumentNullException.ThrowIfNull(query);
        AddPredicate(conjunction, (negate ? "not exists (" : "exists (") + ImportSubquery(query, query.ToSql()) + ")");
        return this;
    }

    internal int WhereClauseCount => predicates.Count;
    internal void GroupWhereClauses(int from = 0)
    {
        if (predicates.Count <= from) return;
        var clauses = predicates.Skip(from).ToArray();
        var conjunction = clauses[0].StartsWith("or ", StringComparison.Ordinal) ? "or" : "and";
        if (clauses[0].StartsWith("or ", StringComparison.Ordinal)) clauses[0] = clauses[0][3..];
        else if (clauses[0].StartsWith("and ", StringComparison.Ordinal)) clauses[0] = clauses[0][4..];
        predicates.RemoveRange(from, predicates.Count - from);
        AddPredicate(conjunction, "(" + string.Join(" ", clauses) + ")");
    }

    internal SqliteQueryBuilder WhereRelatedCount(SqliteQueryBuilder query, string comparison, long count, bool or)
    {
        ValidateComparison(comparison);
        query.ApplyBeforeQueryCallbacks();
        var sql = ImportSubquery(query, query.CompileSelect("count(*)", includeOrdering: true));
        AddPredicate(or ? "or" : "and", "(" + sql + ") " + comparison + " " + Bind(count));
        return this;
    }

    private string ImportSubquery(SqliteQueryBuilder query, string sql, Func<object?, string>? bind = null)
    {
        bind ??= Bind;
        return ImportQueryBindings(query, sql, bind);
    }

    internal static string ImportQueryBindings(SqliteQueryBuilder query, string sql, Func<object?, string> bind)
    {
        var values = query.AllBindingValues().ToDictionary(pair => pair.Name, pair => pair.Value, StringComparer.Ordinal);
        var imported = new Dictionary<string, string>(StringComparer.Ordinal);
        // Quoted tokens and comments are consumed before recognizing named SQL parameters.
        const string tokens = """'(?:''|[^'])*'|"(?:""|[^"])*"|\x60(?:\x60\x60|[^\x60])*\x60|\[[^\]]*\]|--[^\r\n]*|/\*[\s\S]*?\*/|@[A-Za-z_][A-Za-z0-9_]*""";
        return Regex.Replace(sql, tokens, match =>
        {
            if (!match.Value.StartsWith('@') || !values.TryGetValue(match.Value, out var value)) return match.Value;
            if (!imported.TryGetValue(match.Value, out var name)) imported[match.Value] = name = bind(value);
            return name;
        });
    }

    public SqliteQueryBuilder WhereRaw(string sql, params object?[] values)
    {
        AddPredicate("and", BindRaw(sql, values, Bind));
        return this;
    }

    public SqliteQueryBuilder OrWhereRaw(string sql, params object?[] values)
    {
        AddPredicate("or", BindRaw(sql, values, Bind));
        return this;
    }

    private string Bind(object? value)
    {
        if (value is ISqlExpression expression) return SqlExpressionText.Capture(expression);
        var name = FormattableString.Invariant($"@p{whereBindingOffset + bindings.Count}");
        bindings.Add((name, value ?? DBNull.Value));
        return name;
    }

    public SqliteQueryBuilder WhereDate(string column, object value) => WhereDate(column, "=", value);

    public SqliteQueryBuilder WhereDate(string column, string comparison, object value) =>
        AddDateComparison("and", column, comparison, value);

    public SqliteQueryBuilder OrWhereDate(string column, object value) => OrWhereDate(column, "=", value);

    public SqliteQueryBuilder OrWhereDate(string column, string comparison, object value) =>
        AddDateComparison("or", column, comparison, value);

    private SqliteQueryBuilder AddDateComparison(string conjunction, object column, string comparison, object value)
    {
        object date = value switch
        {
            ISqlExpression expression => expression,
            DateOnly day => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            DateTime time => time.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            DateTimeOffset instant => instant.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            string text => text,
            _ => throw new ArgumentException("Expected a date, timestamp, or date string.", nameof(value))
        };
        return AddFormattedComparison(conjunction, column, comparison, "%Y-%m-%d", date);
    }

    public SqliteQueryBuilder WhereTime(string column, object value) => WhereTime(column, "=", value);

    public SqliteQueryBuilder WhereTime(string column, string comparison, object value) =>
        AddTimeComparison("and", column, comparison, value);

    public SqliteQueryBuilder OrWhereTime(string column, object value) => OrWhereTime(column, "=", value);

    public SqliteQueryBuilder OrWhereTime(string column, string comparison, object value) =>
        AddTimeComparison("or", column, comparison, value);

    private SqliteQueryBuilder AddTimeComparison(string conjunction, object column, string comparison, object value)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        object time = value switch
        {
            ISqlExpression expression => expression,
            TimeOnly clock => clock.ToString("HH:mm:ss", culture),
            DateTime timestamp => timestamp.ToString("HH:mm:ss", culture),
            DateTimeOffset instant => instant.ToString("HH:mm:ss", culture),
            string text => text,
            _ => throw new ArgumentException("Expected a time, timestamp, or time string.", nameof(value))
        };
        return AddFormattedComparison(conjunction, column, comparison, "%H:%M:%S", time);
    }

    public SqliteQueryBuilder WhereDay(string column, object value) => WhereDay(column, "=", value);

    public SqliteQueryBuilder WhereDay(string column, string comparison, object value) =>
        AddCalendarPart("and", column, comparison, "%d", "dd", value);

    public SqliteQueryBuilder OrWhereDay(string column, object value) => OrWhereDay(column, "=", value);

    public SqliteQueryBuilder OrWhereDay(string column, string comparison, object value) =>
        AddCalendarPart("or", column, comparison, "%d", "dd", value);

    public SqliteQueryBuilder WhereMonth(string column, object value) => WhereMonth(column, "=", value);

    public SqliteQueryBuilder WhereMonth(string column, string comparison, object value) =>
        AddCalendarPart("and", column, comparison, "%m", "MM", value);

    public SqliteQueryBuilder OrWhereMonth(string column, object value) => OrWhereMonth(column, "=", value);

    public SqliteQueryBuilder OrWhereMonth(string column, string comparison, object value) =>
        AddCalendarPart("or", column, comparison, "%m", "MM", value);

    public SqliteQueryBuilder WhereYear(string column, object value) => WhereYear(column, "=", value);

    public SqliteQueryBuilder WhereYear(string column, string comparison, object value) =>
        AddCalendarPart("and", column, comparison, "%Y", "yyyy", value);

    public SqliteQueryBuilder OrWhereYear(string column, object value) => OrWhereYear(column, "=", value);

    public SqliteQueryBuilder OrWhereYear(string column, string comparison, object value) =>
        AddCalendarPart("or", column, comparison, "%Y", "yyyy", value);

    private SqliteQueryBuilder AddCalendarPart(string conjunction, object column, string comparison, string format, string dateFormat, object value)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        object part = value switch
        {
            ISqlExpression expression => expression,
            DateOnly date => date.ToString(dateFormat, culture),
            DateTime time => time.ToString(dateFormat, culture),
            DateTimeOffset instant => instant.ToString(dateFormat, culture),
            int or string when format == "%Y" => value,
            int number => number.ToString("D2", culture),
            string text => int.Parse(text, culture).ToString("D2", culture),
            _ => throw new ArgumentException("Expected a calendar part or date.", nameof(value))
        };
        return AddFormattedComparison(conjunction, column, comparison, format, part);
    }

    private SqliteQueryBuilder AddFormattedComparison(string conjunction, object column, string comparison, string format, object value)
    {
        ValidateComparison(comparison);
        var identifier = column is string name ? Wrap(name) : SqlExpressionText.Capture((ISqlExpression)column);
        AddPredicate(conjunction, $"strftime('{format}', {identifier}) {comparison} cast({Bind(value)} as text)");
        return this;
    }

    public SqliteQueryBuilder WhereLike(string column, string pattern, bool caseSensitive = false) =>
        AddPattern("and", column, pattern, caseSensitive, false);

    public SqliteQueryBuilder OrWhereLike(string column, string pattern, bool caseSensitive = false) =>
        AddPattern("or", column, pattern, caseSensitive, false);

    public SqliteQueryBuilder WhereNotLike(string column, string pattern, bool caseSensitive = false) =>
        AddPattern("and", column, pattern, caseSensitive, true);

    public SqliteQueryBuilder OrWhereNotLike(string column, string pattern, bool caseSensitive = false) =>
        AddPattern("or", column, pattern, caseSensitive, true);

    private SqliteQueryBuilder AddPattern(string conjunction, string column, string pattern, bool caseSensitive, bool negate)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return AddPatternSql(conjunction, Wrap(column), pattern, caseSensitive, negate);
    }

    private SqliteQueryBuilder AddPatternSql(string conjunction, string identifier, string pattern, bool caseSensitive, bool negate)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        var comparison = caseSensitive ? "glob" : "like";
        if (negate) comparison = "not " + comparison;
        if (caseSensitive)
            pattern = pattern.Replace("*", "[*]").Replace("?", "[?]").Replace("%", "*").Replace("_", "?");
        AddPredicate(conjunction, $"{identifier} {comparison} {Bind(pattern)}");
        return this;
    }

    public SqliteQueryBuilder WhereIn<T>(string column, IEnumerable<T> values) =>
        AddMembership("and", column, values, false);

    public SqliteQueryBuilder WhereNotIn<T>(string column, IEnumerable<T> values) =>
        AddMembership("and", column, values, true);

    public SqliteQueryBuilder OrWhereIn<T>(string column, IEnumerable<T> values) =>
        AddMembership("or", column, values, false);

    public SqliteQueryBuilder OrWhereNotIn<T>(string column, IEnumerable<T> values) =>
        AddMembership("or", column, values, true);

    private SqliteQueryBuilder AddMembership<T>(string conjunction, string column, IEnumerable<T> values, bool negate)
    {
        AddPredicate(conjunction, CompileMembership(column, values, negate, Bind));
        return this;
    }

    internal static string CompileMembership<T>(string column, IEnumerable<T> values, bool negate, Func<object?, string> bind) =>
        CompileMembershipSql(Wrap(column), values, negate, bind);

    internal static string CompileMembershipSql<T>(string identifier, IEnumerable<T> values, bool negate, Func<object?, string> bind)
    {
        var items = values.Select(item => item is ISqlExpression expression ? new SqlExpression(SqlExpressionText.Capture(expression)) : (object?)item).ToArray();
        if (items.Any(item => item is System.Collections.IEnumerable and not string and not byte[]))
            throw new ArgumentException("Membership values must be a flat sequence.", nameof(values));

        if (items.Length == 0) return negate ? "1 = 1" : "0 = 1";
        var parameters = string.Join(", ", items.Select(item => bind(item)));
        return $"{identifier} {(negate ? "not in" : "in")} ({parameters})";
    }

    public SqliteQueryBuilder WhereBetween(string column, object? lower, object? upper) =>
        AddRange("and", column, "between", lower, upper);

    public SqliteQueryBuilder WhereNotBetween(string column, object? lower, object? upper) =>
        AddRange("and", column, "not between", lower, upper);

    public SqliteQueryBuilder OrWhereBetween(string column, object? lower, object? upper) =>
        AddRange("or", column, "between", lower, upper);

    public SqliteQueryBuilder OrWhereNotBetween(string column, object? lower, object? upper) =>
        AddRange("or", column, "not between", lower, upper);

    private SqliteQueryBuilder AddRange(string conjunction, object column, string comparison, object? lower, object? upper)
    {
        AddPredicate(conjunction, $"{WrapRangeOperand(column)} {comparison} {Bind(lower)} and {Bind(upper)}");
        return this;
    }

    public SqliteQueryBuilder WhereBetweenColumns(string column, string lower, string upper) =>
        AddColumnRange("and", column, "between", lower, upper);

    public SqliteQueryBuilder WhereNotBetweenColumns(string column, string lower, string upper) =>
        AddColumnRange("and", column, "not between", lower, upper);

    public SqliteQueryBuilder OrWhereBetweenColumns(string column, string lower, string upper) =>
        AddColumnRange("or", column, "between", lower, upper);

    public SqliteQueryBuilder OrWhereNotBetweenColumns(string column, string lower, string upper) =>
        AddColumnRange("or", column, "not between", lower, upper);

    public SqliteQueryBuilder WhereBetweenColumns(object column, object lower, object upper) =>
        AddColumnRange("and", column, "between", lower, upper);

    public SqliteQueryBuilder WhereNotBetweenColumns(object column, object lower, object upper) =>
        AddColumnRange("and", column, "not between", lower, upper);

    public SqliteQueryBuilder OrWhereBetweenColumns(object column, object lower, object upper) =>
        AddColumnRange("or", column, "between", lower, upper);

    public SqliteQueryBuilder OrWhereNotBetweenColumns(object column, object lower, object upper) =>
        AddColumnRange("or", column, "not between", lower, upper);

    public SqliteQueryBuilder WhereBetweenColumnsSubquery(Action<SqliteQueryBuilder> column, object lower, object upper) =>
        WhereBetweenColumns(BuildScalarQuery(column), lower, upper);

    public SqliteQueryBuilder WhereNotBetweenColumnsSubquery(Action<SqliteQueryBuilder> column, object lower, object upper) =>
        WhereNotBetweenColumns(BuildScalarQuery(column), lower, upper);

    public SqliteQueryBuilder OrWhereBetweenColumnsSubquery(Action<SqliteQueryBuilder> column, object lower, object upper) =>
        OrWhereBetweenColumns(BuildScalarQuery(column), lower, upper);

    public SqliteQueryBuilder OrWhereNotBetweenColumnsSubquery(Action<SqliteQueryBuilder> column, object lower, object upper) =>
        OrWhereNotBetweenColumns(BuildScalarQuery(column), lower, upper);

    private SqliteQueryBuilder AddColumnRange(string conjunction, object column, string comparison, object lower, object upper)
    {
        var bounds = $"{WrapRangeOperand(lower)} and {WrapRangeOperand(upper)}";
        var identifier = WrapRangeOperand(PrepareScalarValue(column));
        AddPredicate(conjunction, $"{identifier} {comparison} {bounds}");
        return this;
    }

    public SqliteQueryBuilder WhereValueBetween(object? value, string lower, string upper) =>
        AddValueRange("and", value, "between", lower, upper);

    public SqliteQueryBuilder WhereValueNotBetween(object? value, string lower, string upper) =>
        AddValueRange("and", value, "not between", lower, upper);

    public SqliteQueryBuilder OrWhereValueBetween(object? value, string lower, string upper) =>
        AddValueRange("or", value, "between", lower, upper);

    public SqliteQueryBuilder OrWhereValueNotBetween(object? value, string lower, string upper) =>
        AddValueRange("or", value, "not between", lower, upper);

    public SqliteQueryBuilder WhereValueBetween(object? value, object lower, object upper) =>
        AddValueRange("and", value, "between", lower, upper);

    public SqliteQueryBuilder WhereValueNotBetween(object? value, object lower, object upper) =>
        AddValueRange("and", value, "not between", lower, upper);

    public SqliteQueryBuilder OrWhereValueBetween(object? value, object lower, object upper) =>
        AddValueRange("or", value, "between", lower, upper);

    public SqliteQueryBuilder OrWhereValueNotBetween(object? value, object lower, object upper) =>
        AddValueRange("or", value, "not between", lower, upper);

    private static string WrapRangeOperand(object? operand) => operand switch
    {
        string column => Wrap(column),
        ISqlExpression expression => SqlExpressionText.Capture(expression),
        _ => throw new ArgumentException("Expected a column name or SQL expression.", nameof(operand))
    };

    private SqliteQueryBuilder AddValueRange(string conjunction, object? value, string comparison, object lower, object upper)
    {
        var bounds = $"{WrapRangeOperand(lower)} and {WrapRangeOperand(upper)}";
        AddPredicate(conjunction, $"{Bind(value)} {comparison} {bounds}");
        return this;
    }

    public SqliteQueryBuilder WhereColumn(string first, string comparison, string second) =>
        AddColumnComparison("and", first, comparison, second);

    public SqliteQueryBuilder OrWhereColumn(string first, string second) => OrWhereColumn(first, "=", second);

    public SqliteQueryBuilder OrWhereColumn(string first, string comparison, string second) =>
        AddColumnComparison("or", first, comparison, second);

    private SqliteQueryBuilder AddColumnComparison(string conjunction, string first, string comparison, string second)
    {
        AddPredicate(conjunction, CompileColumnComparison(new(first, comparison, second)));
        return this;
    }

    public SqliteQueryBuilder WhereColumn(IEnumerable<ColumnComparison> comparisons) =>
        AddColumnGroup("and", comparisons);

    public SqliteQueryBuilder OrWhereColumn(IEnumerable<ColumnComparison> comparisons) =>
        AddColumnGroup("or", comparisons);

    private SqliteQueryBuilder AddColumnGroup(string conjunction, IEnumerable<ColumnComparison> comparisons)
    {
        var predicate = string.Join($" {conjunction} ", comparisons.Select(CompileColumnComparison));
        if (predicate.Length > 0) AddPredicate(conjunction, $"({predicate})");
        return this;
    }

    internal static string CompileColumnComparison(ColumnComparison comparison)
    {
        ValidateComparison(comparison.Operator);
        return $"{Wrap(comparison.First)} {comparison.Operator} {Wrap(comparison.Second)}";
    }

    private static void ValidateComparison(string comparison)
    {
        if (comparison is not ("=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">=" or "like" or "not like" or "&" or "|" or "<<" or ">>"))
            throw new ArgumentException("Expected a comparison operator.", nameof(comparison));
    }

    private static void ValidateComparisonOperand(string comparison, object? value)
    {
        ValidateComparison(comparison);
        if ((value is null or DBNull) && (comparison is "&" or "|" or "<<" or ">>"))
            throw new ArgumentException("Illegal operator and value combination.", nameof(value));
    }

    public SqliteQueryBuilder WhereNull(params string[] columns) => AddNullChecks("and", "is null", columns);

    public SqliteQueryBuilder WhereNotNull(params string[] columns) => AddNullChecks("and", "is not null", columns);

    public SqliteQueryBuilder OrWhereNull(params string[] columns) => AddNullChecks("or", "is null", columns);

    public SqliteQueryBuilder OrWhereNotNull(params string[] columns) => AddNullChecks("or", "is not null", columns);

    private SqliteQueryBuilder AddNullChecks(string conjunction, string comparison, string[] columns)
    {
        foreach (var column in Array.ConvertAll(columns, Wrap))
            AddPredicate(conjunction, $"{column} {comparison}");
        return this;
    }

    private void AddPredicate(string conjunction, string predicate)
    {
        predicates.Add(predicates.Count == 0 ? predicate : $"{conjunction} {predicate}");
    }

    public SqliteQueryBuilder GroupBy(params string[] columns)
    {
        var identifiers = Array.ConvertAll(columns, Wrap);
        groups.AddRange(identifiers);
        return this;
    }

    public SqliteQueryBuilder Having(string column, object? value) => Having(column, "=", value);

    public SqliteQueryBuilder Having(ISqlConditionExpression condition) => AddHavingCondition("and", CaptureConditionExpression(condition));

    public SqliteQueryBuilder OrHaving(ISqlConditionExpression condition) => AddHavingCondition("or", CaptureConditionExpression(condition));

    public SqliteQueryBuilder Having(string column, string comparison, object? value) =>
        AddHaving("and", column, comparison, value);

    public SqliteQueryBuilder OrHaving(string column, object? value) => OrHaving(column, "=", value);

    public SqliteQueryBuilder OrHaving(string column, string comparison, object? value) =>
        AddHaving("or", column, comparison, value);

    private SqliteQueryBuilder AddHaving(string conjunction, string column, string comparison, object? value)
    {
        ValidateComparisonOperand(comparison, value);
        return AddHavingCondition(conjunction, $"{Wrap(column)} {comparison} {BindHaving(value)}");
    }

    public SqliteQueryBuilder Having(Action<SqliteQueryBuilder> configure) => AddNestedHaving("and", configure);

    public SqliteQueryBuilder OrHaving(Action<SqliteQueryBuilder> configure) => AddNestedHaving("or", configure);

    private SqliteQueryBuilder AddNestedHaving(string conjunction, Action<SqliteQueryBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var nested = new SqliteQueryBuilder(table, havingBindingOffset + havingValues.Count);
        configure(nested);
        if (nested.havings.Count == 0) return this;
        havingValues.AddRange(nested.havingValues);
        return AddHavingCondition(conjunction, $"({string.Join(" ", nested.havings)})");
    }

    public SqliteQueryBuilder HavingRaw(string sql)
    {
        ArgumentException.ThrowIfNullOrEmpty(sql);
        return AddHavingCondition("and", sql);
    }

    public SqliteQueryBuilder OrHavingRaw(string sql)
    {
        ArgumentException.ThrowIfNullOrEmpty(sql);
        return AddHavingCondition("or", sql);
    }

    public SqliteQueryBuilder HavingRaw(string sql, params object?[] values) =>
        AddBoundHavingRaw("and", sql, values);

    public SqliteQueryBuilder OrHavingRaw(string sql, params object?[] values) =>
        AddBoundHavingRaw("or", sql, values);

    private SqliteQueryBuilder AddBoundHavingRaw(string conjunction, string sql, object?[] values) =>
        AddHavingCondition(conjunction, BindRaw(sql, values, BindHaving));

    public SqliteQueryBuilder GroupByRaw(string sql, params object?[] values)
    {
        groups.Add(BindRaw(sql, values, value =>
        {
            var name = FormattableString.Invariant($"@g{groupValues.Count}");
            groupValues.Add(value);
            return name;
        }));
        return this;
    }

    internal static string BindRaw(string sql, object?[] values, Func<object?, string> bind)
    {
        ArgumentException.ThrowIfNullOrEmpty(sql);
        ArgumentNullException.ThrowIfNull(values);
        // Consume SQLite quoted tokens and comments before recognizing positional placeholders.
        const string tokens = """'(?:''|[^'])*'|"(?:""|[^"])*"|\x60(?:\x60\x60|[^\x60])*\x60|\[[^\]]*\]|--[^\r\n]*|/\*[\s\S]*?\*/|\?[0-9]*""";
        var placeholders = Regex.Matches(sql, tokens)
            .Where(match => match.Value.StartsWith('?')).ToArray();
        if (placeholders.Length != values.Length || placeholders.Any(match => match.Length != 1))
            throw new ArgumentException("Supply one value for each unnumbered SQL placeholder.", nameof(values));
        var captured = values.Select(value => value is ISqlExpression expression ? new SqlExpression(SqlExpressionText.Capture(expression)) : value).ToArray();
        var result = new System.Text.StringBuilder();
        var position = 0;
        for (int i = 0; i < placeholders.Length; i++)
        {
            var placeholder = placeholders[i];
            result.Append(sql, position, placeholder.Index - position);
            result.Append(bind(captured[i]));
            position = placeholder.Index + placeholder.Length;
        }
        result.Append(sql, position, sql.Length - position);
        return result.ToString();
    }

    public SqliteQueryBuilder HavingNull(string column) =>
        AddHavingCondition("and", $"{Wrap(column)} is null");

    public SqliteQueryBuilder OrHavingNull(string column) =>
        AddHavingCondition("or", $"{Wrap(column)} is null");

    public SqliteQueryBuilder HavingNotNull(string column) =>
        AddHavingCondition("and", $"{Wrap(column)} is not null");

    public SqliteQueryBuilder OrHavingNotNull(string column) =>
        AddHavingCondition("or", $"{Wrap(column)} is not null");

    public SqliteQueryBuilder HavingBetween(string column, params object?[] bounds)
        => AddHavingBetween("and", column, bounds);

    public SqliteQueryBuilder OrHavingBetween(string column, params object?[] bounds)
        => AddHavingBetween("or", column, bounds);

    public SqliteQueryBuilder HavingNotBetween(string column, params object?[] bounds)
        => AddHavingBetween("and", column, bounds, true);

    public SqliteQueryBuilder OrHavingNotBetween(string column, params object?[] bounds)
        => AddHavingBetween("or", column, bounds, true);

    private SqliteQueryBuilder AddHavingBetween(string conjunction, object column, object?[] bounds, bool not = false)
    {
        var values = FlattenBounds(bounds).Take(2).ToArray();
        if (values.Length < 2)
            throw new ArgumentException("A range requires two bounds.", nameof(bounds));
        var comparison = not ? "not between" : "between";
        return AddHavingCondition(conjunction, $"{WrapRangeOperand(column)} {comparison} {BindHaving(values[0])} and {BindHaving(values[1])}");
    }

    private static IEnumerable<object?> FlattenBounds(Array bounds)
    {
        foreach (var value in bounds)
        {
            if (value is Array nested && value is not byte[])
            {
                foreach (var item in FlattenBounds(nested)) yield return item;
            }
            else yield return value;
        }
    }

    private string BindHaving(object? value)
    {
        if (value is ISqlExpression expression) return SqlExpressionText.Capture(expression);
        var name = FormattableString.Invariant($"@h{havingBindingOffset + havingValues.Count}");
        havingValues.Add(value);
        return name;
    }

    private SqliteQueryBuilder AddHavingCondition(string conjunction, string condition)
    {
        havings.Add(havings.Count == 0 ? condition : $"{conjunction} {condition}");
        return this;
    }

    public SqliteQueryBuilder Limit(long? value)
    {
        if (value is null or >= 0) { if (HasUnions) unionLimit = value; else limit = value; }
        return this;
    }

    public SqliteQueryBuilder GroupLimit(long value, string column)
    {
        ArgumentException.ThrowIfNullOrEmpty(column);
        if (value >= 0) groupLimit = (value, column);
        return this;
    }

    public SqliteQueryBuilder Offset(long value)
    {
        if (HasUnions) unionOffset = Math.Max(0, value); else offset = Math.Max(0, value);
        return this;
    }

    public SqliteQueryBuilder ForPage(int page, int perPage = 15) =>
        Offset(((long)page - 1) * perPage).Limit(perPage);

    public SqliteQueryBuilder ForPageBeforeId(int perPage = 15, long? lastId = 0, string column = "id") =>
        PageByKey(perPage, lastId, column, before: true);

    public SqliteQueryBuilder ForPageAfterId(int perPage = 15, long? lastId = 0, string column = "id") =>
        PageByKey(perPage, lastId, column, before: false);

    internal SqliteQueryBuilder PageByKey(long perPage, object? lastId, string column, bool before)
    {
        if (lastId is not null) Where(column, before ? "<" : ">", lastId);
        else WhereNotNull(column);
        orders.RemoveAll(order => order.Column == column);
        return OrderBy(column, before ? "desc" : "asc").Limit(perPage);
    }

    public SqliteQueryBuilder OrderBy(string column, string direction = "asc")
    {
        (HasUnions ? unionOrders : orders).Add(CompileOrder(column, direction));
        return this;
    }

    public SqliteQueryBuilder OrderByRaw(string sql, params object?[] values)
    {
        var expression = BindRaw(sql, values, BindOrder);
        (HasUnions ? unionOrders : orders).Add(("", expression));
        return this;
    }

    private string BindOrder(object? value)
    {
        var target = HasUnions ? unionOrderValues : orderValues;
        var name = HasUnions ? FormattableString.Invariant($"@uo{target.Count}") : FormattableString.Invariant($"@o{target.Count}");
        target.Add(value);
        return name;
    }

    public SqliteQueryBuilder InRandomOrder() => OrderByRaw("RANDOM()");

    public SqliteQueryBuilder OrderByDesc(string column) => OrderBy(column, "desc");

    public SqliteQueryBuilder Latest(string column = "created_at") => OrderByDesc(column);

    public SqliteQueryBuilder Oldest(string column = "created_at") => OrderBy(column);

    public SqliteQueryBuilder Reorder()
    {
        orders.Clear();
        orderValues.Clear();
        unionOrders.Clear();
        unionOrderValues.Clear();
        return this;
    }

    public SqliteQueryBuilder Reorder(string column, string direction = "asc")
    {
        var replacement = CompileOrder(column, direction);
        Reorder();
        (HasUnions ? unionOrders : orders).Add(replacement);
        return this;
    }

    private static (string Column, string Sql) CompileOrder(string column, string direction)
    {
        var normalized = direction?.ToLowerInvariant();
        if (normalized is not ("asc" or "desc"))
            throw new ArgumentException("Order direction must be asc or desc.", nameof(direction));
        return (column, $"{Wrap(column)} {normalized}");
    }

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> Get(
        DbConnection connection, IEnumerable<string>? selectedColumns = null, DbTransaction? transaction = null)
    {
        ApplyBeforeQueryCallbacks();
        using var command = CreateCommand(connection, transaction, CompileProjection(columns ?? selectedColumns?.Select(Wrap)));
        using var reader = command.ExecuteReader();
        var names = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        while (reader.Read())
        {
            rows.Add(ReadRow(reader, names, groupLimit.HasValue));
        }
        return rows;
    }

    private static IReadOnlyDictionary<string, object?> ReadRow(DbDataReader reader, string[] names, bool removeGroupLimitKey)
    {
        var row = new Dictionary<string, object?>(names.Length, StringComparer.Ordinal);
        for (var index = 0; index < names.Length; index++)
        {
            if (removeGroupLimitKey && names[index] == "laravel_row") continue;
            row[names[index]] = reader.IsDBNull(index) ? null : reader.GetValue(index);
        }
        return row;
    }

    public IReadOnlyDictionary<string, object?>? First(
        DbConnection connection, IEnumerable<string>? selectedColumns = null, DbTransaction? transaction = null) =>
        Limit(1).Get(connection, selectedColumns, transaction).FirstOrDefault();

    public IReadOnlyDictionary<string, object?>? Find(
        DbConnection connection, object? id, IEnumerable<string>? selectedColumns = null, DbTransaction? transaction = null) =>
        Where("id", id).First(connection, selectedColumns, transaction);

    public object? FindOr(DbConnection connection, object? id, Func<object?> fallback,
        IEnumerable<string>? selectedColumns = null, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return Find(connection, id, selectedColumns, transaction) ?? fallback();
    }

    public IReadOnlyDictionary<string, object?> FirstOrFail(
        DbConnection connection, IEnumerable<string>? selectedColumns = null, DbTransaction? transaction = null) =>
        First(connection, selectedColumns, transaction) ?? throw new RecordNotFoundException();

    public IReadOnlyDictionary<string, object?> Sole(
        DbConnection connection, IEnumerable<string>? selectedColumns = null, DbTransaction? transaction = null)
    {
        var rows = Limit(2).Get(connection, selectedColumns, transaction);
        return rows.Count switch
        {
            0 => throw new RecordsNotFoundException(),
            1 => rows[0],
            _ => throw new MultipleRecordsFoundException(rows.Count)
        };
    }

    public object? Value(DbConnection connection, string column, DbTransaction? transaction = null) =>
        First(connection, [column], transaction)?.Values.FirstOrDefault();

    public object? SoleValue(DbConnection connection, string column, DbTransaction? transaction = null) =>
        Sole(connection, [column], transaction).Values.First();

    public long Count(DbConnection connection, string column = "*", DbTransaction? transaction = null) =>
        Convert.ToInt64(Aggregate(connection, "count", column, transaction));

    public object Sum(DbConnection connection, string column, DbTransaction? transaction = null) =>
        Aggregate(connection, "sum", column, transaction) ?? 0L;

    public double? Average(DbConnection connection, string column, DbTransaction? transaction = null) =>
        Aggregate(connection, "avg", column, transaction) is { } value ? Convert.ToDouble(value) : null;

    public object? Min(DbConnection connection, string column, DbTransaction? transaction = null) =>
        Aggregate(connection, "min", column, transaction);

    public object? Max(DbConnection connection, string column, DbTransaction? transaction = null) =>
        Aggregate(connection, "max", column, transaction);

    public LaravelDotnet.Pagination.CursorPaginator<IReadOnlyDictionary<string, object?>> CursorPaginate(
        DbConnection connection, int perPage = 15, LaravelDotnet.Pagination.Cursor? cursor = null,
        DbTransaction? transaction = null)
        => CursorPaginate(connection, perPage, cursor, "cursor", transaction);

    public LaravelDotnet.Pagination.CursorPaginator<IReadOnlyDictionary<string, object?>> CursorPaginate(
        DbConnection connection, int perPage, LaravelDotnet.Pagination.Cursor? cursor, string cursorName, DbTransaction? transaction)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(perPage); ArgumentNullException.ThrowIfNull(cursorName);
        var columns = PrepareCursorPage(cursor); Limit((long)perPage + 1);
        var rows = Get(connection, transaction: transaction);
        return new(rows, perPage, row =>
        {
            var parameters = new Dictionary<string, object?>();
            foreach (var column in columns)
            {
                if (!row.TryGetValue(column.Parameter, out var value) || value is null)
                    if (!row.TryGetValue(column.Attribute, out value)) throw new InvalidOperationException($"Cursor ordering column [{column.Parameter}] must be selected.");
                parameters[column.Parameter] = value;
            }
            return parameters;
        }, cursor, new Dictionary<string, object?> { ["path"] = "/", ["cursorName"] = cursorName, ["parameters"] = columns.Select(column => column.Parameter).ToArray() });
    }

    internal IReadOnlyList<(string Parameter, string Attribute)> PrepareCursorPage(LaravelDotnet.Pagination.Cursor? cursor, string? defaultOrder = null)
    {
        if (orders.Count == 0 && unionOrders.Count == 0 && defaultOrder is not null) OrderBy(defaultOrder);
        var selectedOrders = unionOrders.Count > 0 ? unionOrders : orders;
        if (selectedOrders.Count == 0 || selectedOrders.Any(order => order.Column.Length == 0))
            throw new InvalidOperationException("Cursor pagination requires explicit column ordering.");
        var ordering = selectedOrders.Select(order => (order.Column, Descending: order.Sql.EndsWith(" desc", StringComparison.Ordinal))).ToArray();
        var names = ordering.Select(order => order.Column[(order.Column.LastIndexOf('.') + 1)..]).ToArray();
        var backwards = cursor?.PointsToPreviousItems == true;
        var values = cursor is null ? null : ordering.Select((order, index) => cursor.TryGetParameter(order.Column, out var value) ? value : cursor.Parameter(names[index])).ToArray();
        if (values is not null) AddCursorConditions(ordering, values, backwards);
        if (backwards)
        {
            ReverseCursorOrders(orders);
            ReverseCursorOrders(unionOrders);
        }
        return Array.AsReadOnly(ordering.Select((order, index) => (Parameter: order.Column, Attribute: names[index])).ToArray());
    }

    private string ResolveCursorExpression(string column)
    {
        foreach (var selection in columns ?? [])
        {
            var separator = selection.LastIndexOf(" as ", StringComparison.OrdinalIgnoreCase);
            if (separator < 0) continue;
            var alias = selection[(separator + 4)..];
            if (alias == column || alias == Quote(column))
                return selection[..separator];
        }
        return Wrap(column);
    }

    public LaravelDotnet.Pagination.Paginator<IReadOnlyDictionary<string, object?>> SimplePaginate(
        DbConnection connection, int perPage = 15, int page = 1, string pageName = "page", DbTransaction? transaction = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(perPage); ArgumentNullException.ThrowIfNull(pageName);
        page = Math.Max(1, page);
        var items = Offset(((long)page - 1) * perPage).Limit((long)perPage + 1).Get(connection, transaction: transaction);
        return new(items, perPage, page, new Dictionary<string, object?> { ["path"] = "/", ["pageName"] = pageName });
    }

    public LaravelDotnet.Pagination.LengthAwarePaginator<IReadOnlyDictionary<string, object?>> Paginate(
        DbConnection connection, int perPage = 15, int page = 1, DbTransaction? transaction = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(perPage);
        page = Math.Max(1, page);
        var total = GetCountForPagination(connection, transaction: transaction);
        var items = ForPage(page, perPage).Get(connection, transaction: transaction);
        return new(items, total, perPage, page);
    }

    public long GetCountForPagination(DbConnection connection, string column = "*", DbTransaction? transaction = null)
    {
        if (applyingBeforeQueryCallbacks) ApplyBeforeQueryCallbacks();
        if (beforeQueryCallbacks.Count > 0)
        {
            var snapshot = Clone(); snapshot.ApplyBeforeQueryCallbacks();
            return snapshot.GetCountForPagination(connection, column, transaction);
        }
        if (HasUnions)
        {
            var query = Clone(); query.unionOrders.Clear(); query.unionOrderValues.Clear(); query.unionLimit = null; query.unionOffset = null;
            var unionAlias = column.IndexOf(" as ", StringComparison.OrdinalIgnoreCase);
            return Convert.ToInt64(query.UnionAggregate(connection, "count", unionAlias < 0 ? column : column[..unionAlias], transaction));
        }
        var alias = column.IndexOf(" as ", StringComparison.OrdinalIgnoreCase);
        var argument = Wrap(alias < 0 ? column : column[..alias]);
        if (distinct && column != "*") argument = "distinct " + argument;
        var grouped = groups.Count > 0 || havings.Count > 0;
        var projection = columns is null ? (joins.Count > 0 ? tableQualifier + ".*" : "*") : string.Join(", ", columns);
        var aggregate = $"count({argument}) as \"aggregate\"";
        var sql = grouped
            ? $"select {aggregate} from ({CompileSelect(projection, false, false)}) as \"aggregate_table\""
            : CompileSelect(aggregate, false, false);
        using var command = CreateCommand(connection, transaction, sql, includeSelect: grouped, includeOrder: false);
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private object? Aggregate(DbConnection connection, string function, object column, DbTransaction? transaction)
    {
        if (applyingBeforeQueryCallbacks) ApplyBeforeQueryCallbacks();
        if (beforeQueryCallbacks.Count > 0)
        {
            var snapshot = Clone(); snapshot.ApplyBeforeQueryCallbacks();
            return snapshot.Aggregate(connection, function, column, transaction);
        }
        if (HasUnions) return UnionAggregate(connection, function, column, transaction);
        var argument = WrapAggregateOperand(column);
        if (distinct && column is not "*") argument = "distinct " + argument;
        var projection = $"{function}({argument}) as \"aggregate\"";
        var sql = havings.Count == 0
            ? CompileSelect(projection, includeOrdering: groups.Count > 0)
            : $"select {projection} from ({ToSql()}) as \"temp_table\"";
        using var command = CreateCommand(connection, transaction, sql,
            includeSelect: havings.Count > 0, includeOrder: havings.Count > 0 || groups.Count > 0);
        var result = command.ExecuteScalar();
        return result is DBNull ? null : result;
    }

    public bool Exists(DbConnection connection, DbTransaction? transaction = null)
    {
        using var command = CreateCommand(connection, transaction);
        command.CommandText = $"select exists({command.CommandText}) as \"exists\"";
        return Convert.ToBoolean(command.ExecuteScalar());
    }

    public bool DoesntExist(DbConnection connection, DbTransaction? transaction = null) =>
        !Exists(connection, transaction);

    public object? ExistsOr(DbConnection connection, Func<object?> fallback, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return Exists(connection, transaction) ? true : fallback();
    }

    public object? DoesntExistOr(DbConnection connection, Func<object?> fallback, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return DoesntExist(connection, transaction) ? true : fallback();
    }

    public DbCommand CreateCommand(DbConnection connection, DbTransaction? transaction = null) =>
        CreateCommand(connection, transaction, ToSql());

    private string CompileWriteFilter() => limit.HasValue || joins.Count > 0
        ? $" where \"rowid\" in ({CompileSelect(tableQualifier + ".\"rowid\"", includeOrdering: true)})"
        : CompileFilter();

    public int Delete(DbConnection connection, object? id = null, DbTransaction? transaction = null)
    {
        if (id is not null) Where("id", id);
        ApplyBeforeQueryCallbacks();
        using var command = CreateCommand(connection, transaction, $"delete from {from}{CompileWriteFilter()}", limit.HasValue || joins.Count > 0, includeSelect: false);
        return ExecuteAffecting(command, connection);
    }

    public int Update(DbConnection connection, IReadOnlyDictionary<string, object?> values, DbTransaction? transaction = null)
        => ExecuteUpdate(connection, values, null, "+", transaction);

    public int Increment(DbConnection connection, string column, decimal amount = 1, IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        IncrementEach(connection, new Dictionary<string, decimal> { [column] = amount }, extra, transaction);

    public int Decrement(DbConnection connection, string column, decimal amount = 1, IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        DecrementEach(connection, new Dictionary<string, decimal> { [column] = amount }, extra, transaction);

    public int IncrementEach(DbConnection connection, IReadOnlyDictionary<string, decimal> amounts, IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        ExecuteUpdate(connection, extra, amounts, "+", transaction);

    public int DecrementEach(DbConnection connection, IReadOnlyDictionary<string, decimal> amounts, IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        ExecuteUpdate(connection, extra, amounts, "-", transaction);

    private int ExecuteUpdate(DbConnection connection, IReadOnlyDictionary<string, object?>? values, IReadOnlyDictionary<string, decimal>? amounts, string operation, DbTransaction? transaction)
    {
        if (values is not { Count: > 0 } && amounts is not { Count: > 0 })
            throw new ArgumentException("An update requires at least one column.");
        ApplyBeforeQueryCallbacks();
        var filter = CompileWriteFilter();
        using var command = CreateCommand(connection, transaction, "", limit.HasValue || joins.Count > 0, includeSelect: false);
        var assignments = new List<string>();
        if (amounts is not null)
        foreach (var (column, amount) in amounts)
        {
            if (values?.ContainsKey(column) == true) continue;
            var name = FormattableString.Invariant($"@set{assignments.Count}");
            var field = Wrap(column[(column.LastIndexOf('.') + 1)..]);
            assignments.Add($"{field} = {field} {operation} {name}");
            AddParameter(command, name, amount.ToString("G29", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (values is not null)
        foreach (var (column, value, jsonPatch) in PrepareUpdateValues(values))
        {
            var name = FormattableString.Invariant($"@set{assignments.Count}");
            var field = Wrap(column[(column.LastIndexOf('.') + 1)..]);
            if (value is ISqlExpression expression && !jsonPatch) assignments.Add($"{field} = {SqlExpressionText.Capture(expression)}");
            else
            {
                assignments.Add($"{field} = " + (jsonPatch ? $"json_patch(ifnull({field}, json('{{}}')), json({name}))" : name));
                AddParameter(command, name, value);
            }
        }
        command.CommandText = $"update {from} set {string.Join(", ", assignments)}{filter}";
        return ExecuteAffecting(command, connection);
    }

    public bool Insert(DbConnection connection, IReadOnlyDictionary<string, object?> values, DbTransaction? transaction = null)
        => values.Count == 0 || Insert(connection, new[] { values }, transaction);

    public bool Insert(DbConnection connection, IEnumerable<IReadOnlyDictionary<string, object?>> rows, DbTransaction? transaction = null)
    {
        ExecuteInsert(connection, rows, transaction, ignore: false);
        return true;
    }

    public int InsertOrIgnore(DbConnection connection, IReadOnlyDictionary<string, object?> values, DbTransaction? transaction = null) =>
        values.Count == 0 ? 0 : InsertOrIgnore(connection, new[] { values }, transaction);

    public int InsertOrIgnore(DbConnection connection, IEnumerable<IReadOnlyDictionary<string, object?>> rows, DbTransaction? transaction = null) =>
        ExecuteInsert(connection, rows, transaction, ignore: true);

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> InsertOrIgnoreReturning(DbConnection connection,
        IReadOnlyDictionary<string, object?> values, IEnumerable<string>? returning = null,
        IEnumerable<string>? uniqueBy = null, DbTransaction? transaction = null) => values.Count == 0 ? [] :
        InsertOrIgnoreReturning(connection, [values], returning, uniqueBy, transaction);

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> InsertOrIgnoreReturning(DbConnection connection,
        IReadOnlyDictionary<string, object?> values, string uniqueBy, IEnumerable<string>? returning = null,
        DbTransaction? transaction = null) => InsertOrIgnoreReturning(connection, values, returning, [uniqueBy], transaction);

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> InsertOrIgnoreReturning(DbConnection connection,
        IEnumerable<IReadOnlyDictionary<string, object?>> rows, string uniqueBy, IEnumerable<string>? returning = null,
        DbTransaction? transaction = null) => InsertOrIgnoreReturning(connection, rows, returning, [uniqueBy], transaction);

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> InsertOrIgnoreReturning(DbConnection connection,
        IEnumerable<IReadOnlyDictionary<string, object?>> rows, IEnumerable<string>? returning = null,
        IEnumerable<string>? uniqueBy = null, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        using var iterator = rows.GetEnumerator();
        if (!iterator.MoveNext()) return [];
        ApplyBeforeQueryCallbacks();
        var returnedColumns = (returning ?? ["*"]).ToArray();
        if (returnedColumns.Length == 0) throw new ArgumentException("The returning columns must not be empty.", nameof(returning));
        var keys = uniqueBy?.ToArray();
        if (keys is []) throw new ArgumentException("The unique columns must not be empty.", nameof(uniqueBy));
        var fields = iterator.Current.Keys.ToArray();
        if (fields.Length == 0) throw new ArgumentException("Batch rows require at least one column.", nameof(rows));
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var tuples = new List<string>();
        do
        {
            var row = iterator.Current;
            if (row.Count != fields.Length) throw new ArgumentException("Batch rows must have the same columns.", nameof(rows));
            tuples.Add(BindInsertRow(command, fields, row));
        } while (iterator.MoveNext());
        var conflict = keys is null ? "" : $" ({string.Join(", ", keys.Select(Wrap))})";
        command.CommandText = $"insert into {from} ({string.Join(", ", fields.Select(Wrap))}) values {string.Join(", ", tuples)}" +
            $" on conflict{conflict} do nothing returning {string.Join(", ", returnedColumns.Select(Wrap))}";
        using var reader = command.ExecuteReader();
        var names = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
        var result = new List<IReadOnlyDictionary<string, object?>>();
        while (reader.Read())
        {
            var row = new Dictionary<string, object?>(names.Length, StringComparer.Ordinal);
            for (var i = 0; i < names.Length; i++) row[names[i]] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            result.Add(row);
        }
        connection.RecordsHaveBeenModified(result.Count > 0);
        return result;
    }

    public int InsertUsing(DbConnection connection, IEnumerable<string> columns, SqliteQueryBuilder source, DbTransaction? transaction = null) =>
        ExecuteInsertUsing(connection, columns, source, transaction, ignore: false);

    public int InsertOrIgnoreUsing(DbConnection connection, IEnumerable<string> columns, SqliteQueryBuilder source, DbTransaction? transaction = null) =>
        ExecuteInsertUsing(connection, columns, source, transaction, ignore: true);

    private int ExecuteInsertUsing(DbConnection connection, IEnumerable<string> columns, SqliteQueryBuilder source, DbTransaction? transaction, bool ignore)
    {
        ArgumentNullException.ThrowIfNull(source);
        ApplyBeforeQueryCallbacks();
        var fields = columns.ToArray();
        var targetColumns = fields is [] or ["*"] ? "" : $" ({string.Join(", ", fields.Select(Wrap))})";
        var verb = ignore ? "insert or ignore" : "insert";
        var sql = $"{verb} into {from}{targetColumns} {source.ToSql()}";
        using var command = source.CreateCommand(connection, transaction, sql);
        return ExecuteAffecting(command, connection);
    }

    public long InsertGetId(DbConnection connection, IReadOnlyDictionary<string, object?> values,
        string? column = null, DbTransaction? transaction = null)
    {
        ApplyBeforeQueryCallbacks();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var fields = values.Keys.ToArray();
        var clause = fields.Length == 0 ? "default values" :
            $"({string.Join(", ", fields.Select(Wrap))}) values {BindInsertRow(command, fields, values)}";
        var returning = column is null ? "last_insert_rowid()" : Wrap(column);
        command.CommandText = $"insert into {from} {clause} returning {returning}";
        command.Prepare(); connection.RecordsHaveBeenModified();
        var id = command.ExecuteScalar();
        return id is long key ? key : throw new InvalidOperationException("The insert did not return an integer ID.");
    }

    public int Upsert(DbConnection connection, IEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IEnumerable<string> uniqueBy, IEnumerable<string>? updateColumns = null, DbTransaction? transaction = null)
    {
        var keys = uniqueBy.Select(Wrap).ToArray();
        if (keys.Length == 0) throw new ArgumentException("Supply at least one unique column.", nameof(uniqueBy));
        return ExecuteInsert(connection, rows, transaction, false, keys, updateColumns?.ToArray());
    }

    private int ExecuteInsert(DbConnection connection, IEnumerable<IReadOnlyDictionary<string, object?>> rows, DbTransaction? transaction,
        bool ignore, string[]? conflictKeys = null, string[]? updateColumns = null)
    {
        using var iterator = rows.GetEnumerator();
        if (!iterator.MoveNext()) return 0;
        ApplyBeforeQueryCallbacks();
        var columns = iterator.Current.Keys.ToArray();
        if (columns.Length == 0) throw new ArgumentException("Batch rows require at least one column.", nameof(rows));
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var tuples = new List<string>();
        do
        {
            var row = iterator.Current;
            if (row.Count != columns.Length)
                throw new ArgumentException("Batch rows must have the same columns.", nameof(rows));
            tuples.Add(BindInsertRow(command, columns, row));
        } while (iterator.MoveNext());
        var verb = ignore ? "insert or ignore" : "insert";
        command.CommandText = $"{verb} into {from} ({string.Join(", ", columns.Select(Wrap))}) values {string.Join(", ", tuples)}";
        if (conflictKeys is not null)
        {
            if (updateColumns is [])
            {
                ExecuteStatement(command, connection);
                return 1;
            }
            var assignments = (updateColumns ?? columns).Select(Wrap).Select(field => $"{field} = {Quote("excluded")}.{field}");
            command.CommandText += $" on conflict ({string.Join(", ", conflictKeys)}) do update set {string.Join(", ", assignments)}";
        }
        return ignore || conflictKeys is not null ? ExecuteAffecting(command, connection) : ExecuteStatement(command, connection);
    }

    private static int ExecuteAffecting(DbCommand command, DbConnection connection)
    {
        var count = command.ExecuteNonQuery(); connection.RecordsHaveBeenModified(count > 0); return count;
    }
    private static int ExecuteStatement(DbCommand command, DbConnection connection)
    {
        command.Prepare(); connection.RecordsHaveBeenModified(); return command.ExecuteNonQuery();
    }

    private static string BindInsertRow(DbCommand command, string[] columns, IReadOnlyDictionary<string, object?> row)
    {
        var placeholders = new List<string>(columns.Length);
        foreach (var column in columns)
        {
            if (!row.TryGetValue(column, out var value))
                throw new ArgumentException("Batch rows must have the same columns.", nameof(row));
            if (value is ISqlExpression expression)
            {
                placeholders.Add(SqlExpressionText.Capture(expression));
                continue;
            }
            var name = FormattableString.Invariant($"@p{command.Parameters.Count}");
            placeholders.Add(name);
            AddParameter(command, name, value);
        }
        return $"({string.Join(", ", placeholders)})";
    }

    private DbCommand CreateCommand(DbConnection connection, DbTransaction? transaction, string sql, bool includeHaving = true, bool includeSelect = true, bool includeOrder = true)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        for (var i = 0; i < fromValues.Count; i++) AddParameter(command, FormattableString.Invariant($"@f{i}"), fromValues[i]);
        if (includeSelect)
        {
            for (int i = 0; i < selectValues.Count; i++)
                AddParameter(command, FormattableString.Invariant($"@s{i}"), selectValues[i]);
        }
        foreach (var (name, value) in bindings)
            AddParameter(command, name, value);
        if (includeHaving)
        {
            for (int i = 0; i < groupValues.Count; i++)
                AddParameter(command, FormattableString.Invariant($"@g{i}"), groupValues[i]);
            for (int i = 0; i < havingValues.Count; i++)
                AddParameter(command, FormattableString.Invariant($"@h{havingBindingOffset + i}"), havingValues[i]);
            if (includeOrder)
            {
                for (int i = 0; i < orderValues.Count; i++)
                    AddParameter(command, FormattableString.Invariant($"@o{i}"), orderValues[i]);
            }
        }
        foreach (var binding in UnionBindingValues()) AddParameter(command, binding.Name, binding.Value);
        return command;
    }

    private static void AddParameter(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }

    internal static string Wrap(string identifier)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        var aliasIndex = identifier.IndexOf(" as ", StringComparison.OrdinalIgnoreCase);
        var path = aliasIndex < 0 ? identifier : identifier[..aliasIndex];
        var segments = path.Split('.');
        var name = path.Contains("->", StringComparison.Ordinal) ? WrapJsonSelector(path) :
            string.Join(".", segments.Select(segment => segment == "*" ? "*" : Quote(segment)));
        return aliasIndex < 0 ? name : $"{name} as {Quote(identifier[(aliasIndex + 4)..])}";
    }

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";
}
