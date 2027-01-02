namespace LaravelDotnet.Database;

public sealed partial class SqliteJoinClause
{
    private readonly List<string> nestedJoins = [];
    private int nextNestedJoin;

    public SqliteJoinClause Join(string table, object first, object second) => Join(table, first, "=", second);
    public SqliteJoinClause Join(string table, object first, string comparison, object second) =>
        AddNestedJoin("inner", table, join => join.On(first, comparison, second));
    public SqliteJoinClause Join(string table, Action<SqliteJoinClause> configure) => AddNestedJoin("inner", table, configure);
    public SqliteJoinClause JoinWhere(string table, string column, string comparison, object? value) =>
        AddNestedJoin("inner", table, join => join.Where(column, comparison, value));
    public SqliteJoinClause LeftJoin(string table, object first, object second) => LeftJoin(table, first, "=", second);
    public SqliteJoinClause LeftJoin(string table, object first, string comparison, object second) =>
        AddNestedJoin("left", table, join => join.On(first, comparison, second));
    public SqliteJoinClause LeftJoin(string table, Action<SqliteJoinClause> configure) => AddNestedJoin("left", table, configure);
    public SqliteJoinClause LeftJoinWhere(string table, string column, string comparison, object? value) =>
        AddNestedJoin("left", table, join => join.Where(column, comparison, value));
    public SqliteJoinClause RightJoin(string table, object first, object second) => RightJoin(table, first, "=", second);
    public SqliteJoinClause RightJoin(string table, object first, string comparison, object second) =>
        AddNestedJoin("right", table, join => join.On(first, comparison, second));
    public SqliteJoinClause RightJoin(string table, Action<SqliteJoinClause> configure) => AddNestedJoin("right", table, configure);
    public SqliteJoinClause RightJoinWhere(string table, string column, string comparison, object? value) =>
        AddNestedJoin("right", table, join => join.Where(column, comparison, value));
    public SqliteJoinClause CrossJoin(string table, object first, object second) => CrossJoin(table, first, "=", second);
    public SqliteJoinClause CrossJoin(string table, object first, string comparison, object second) =>
        AddNestedJoin("cross", table, join => join.On(first, comparison, second));
    public SqliteJoinClause CrossJoin(string table, Action<SqliteJoinClause> configure) => AddNestedJoin("cross", table, configure);
    public SqliteJoinClause CrossJoin(string table) => AddNestedJoin("cross", table, null);

    private SqliteJoinClause AddNestedJoin(string kind, string table, Action<SqliteJoinClause>? configure)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        if (kind != "cross") ArgumentNullException.ThrowIfNull(configure);
        var tableSql = SqliteQueryBuilder.Wrap(table);
        var nested = new SqliteJoinClause(FormattableString.Invariant($"{scope}_n{nextNestedJoin++}"));
        configure?.Invoke(nested);
        nestedJoins.Add(kind + " join " + nested.CompileTable(tableSql) + nested.Compile());
        nestedBindings.AddRange(nested.Bindings);
        return this;
    }

    internal string CompileTable(string tableSql) => nestedJoins.Count == 0 ? tableSql :
        "(" + tableSql + " " + string.Join(" ", nestedJoins) + ")";
}
