namespace LaravelDotnet.Database;

public sealed partial class SqliteJoinClause
{
    private readonly List<string> conditions = [];

    private readonly string scope;
    private int nextGroup;
    private readonly List<(string Name, object Value)> ownBindings = [];
    private readonly List<(string Name, object Value)> nestedBindings = [];
    internal IEnumerable<(string Name, object Value)> Bindings => nestedBindings.Concat(ownBindings);

    internal SqliteJoinClause(int scope) : this(scope.ToString(System.Globalization.CultureInfo.InvariantCulture)) { }

    private SqliteJoinClause(string scope) => this.scope = scope;

    public SqliteJoinClause Where(Action<SqliteJoinClause> configure) => Group("and", configure);
    public SqliteJoinClause OrWhere(Action<SqliteJoinClause> configure) => Group("or", configure);
    public SqliteJoinClause On(Action<SqliteJoinClause> configure) => Group("and", configure);
    public SqliteJoinClause OrOn(Action<SqliteJoinClause> configure) => Group("or", configure);

    private SqliteJoinClause Group(string conjunction, Action<SqliteJoinClause> configure)
    {
        var nested = new SqliteJoinClause(FormattableString.Invariant($"{scope}_g{nextGroup++}"));
        configure(nested);
        if (nested.conditions.Count == 0) return this;
        ownBindings.AddRange(nested.Bindings);
        return Append(conjunction, $"({string.Join(" ", nested.conditions)})");
    }

    public SqliteJoinClause Where(string column, object? value) => Where(column, "=", value);
    public SqliteJoinClause Where(string column, string comparison, object? value) =>
        Append("and", SqliteQueryBuilder.CompileValueComparison(column, comparison, value, Bind));

    public SqliteJoinClause OrWhere(string column, object? value) => OrWhere(column, "=", value);
    public SqliteJoinClause OrWhere(string column, string comparison, object? value) =>
        Append("or", SqliteQueryBuilder.CompileValueComparison(column, comparison, value, Bind));

    private string Bind(object? value)
    {
        if (value is ISqlExpression expression) return SqlExpressionText.Capture(expression);
        var name = FormattableString.Invariant($"@j{scope}_{ownBindings.Count}");
        ownBindings.Add((name, value ?? DBNull.Value));
        return name;
    }

    public SqliteJoinClause WhereNull(string column) => Where(column, "=", null);

    public SqliteJoinClause WhereNotNull(string column) => Where(column, "!=", null);

    public SqliteJoinClause OrWhereNull(string column) => OrWhere(column, "=", null);

    public SqliteJoinClause OrWhereNotNull(string column) => OrWhere(column, "!=", null);

    public SqliteJoinClause WhereIn<T>(string column, IEnumerable<T> values) =>
        Append("and", SqliteQueryBuilder.CompileMembership(column, values, false, Bind));

    public SqliteJoinClause OrWhereIn<T>(string column, IEnumerable<T> values) =>
        Append("or", SqliteQueryBuilder.CompileMembership(column, values, false, Bind));

    public SqliteJoinClause WhereNotIn<T>(string column, IEnumerable<T> values) =>
        Append("and", SqliteQueryBuilder.CompileMembership(column, values, true, Bind));

    public SqliteJoinClause OrWhereNotIn<T>(string column, IEnumerable<T> values) =>
        Append("or", SqliteQueryBuilder.CompileMembership(column, values, true, Bind));

    public SqliteJoinClause On(string first, string second) => On(first, "=", second);

    public SqliteJoinClause On(string first, string comparison, string second) =>
        Add("and", new(first, comparison, second));

    public SqliteJoinClause OrOn(string first, string second) => OrOn(first, "=", second);

    public SqliteJoinClause OrOn(string first, string comparison, string second) =>
        Add("or", new(first, comparison, second));

    private SqliteJoinClause Add(string conjunction, ColumnComparison comparison)
        => Append(conjunction, SqliteQueryBuilder.CompileColumnComparison(comparison));

    private SqliteJoinClause Append(string conjunction, string predicate)
    {
        conditions.Add(conditions.Count == 0 ? predicate : $"{conjunction} {predicate}");
        return this;
    }

    internal string Compile() => conditions.Count == 0 ? "" : " on " + string.Join(" ", conditions);
}
