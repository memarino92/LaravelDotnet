namespace LaravelDotnet.Database;

internal interface ISqlSubquerySource { SqliteQueryBuilder ToBase(); }

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder Where(SqliteQueryBuilder query, object? value) => Where(query, "=", value);
    public SqliteQueryBuilder Where(SqliteQueryBuilder query, string comparison, object? value) => AddScalarComparison("and", query, comparison, value);
    public SqliteQueryBuilder OrWhere(SqliteQueryBuilder query, object? value) => OrWhere(query, "=", value);
    public SqliteQueryBuilder OrWhere(SqliteQueryBuilder query, string comparison, object? value) => AddScalarComparison("or", query, comparison, value);
    public SqliteQueryBuilder Where(SqlExpression expression, object? value) => Where(expression, "=", value);
    public SqliteQueryBuilder Where(SqlExpression expression, string comparison, object? value) => AddExpressionComparison("and", expression, comparison, value);
    public SqliteQueryBuilder OrWhere(SqlExpression expression, object? value) => OrWhere(expression, "=", value);
    public SqliteQueryBuilder OrWhere(SqlExpression expression, string comparison, object? value) => AddExpressionComparison("or", expression, comparison, value);
    public SqliteQueryBuilder Where(Action<SqliteQueryBuilder> query, object? value) => Where(BuildScalarQuery(query), value);
    public SqliteQueryBuilder Where(Action<SqliteQueryBuilder> query, string comparison, object? value) => Where(BuildScalarQuery(query), comparison, value);
    public SqliteQueryBuilder OrWhere(Action<SqliteQueryBuilder> query, object? value) => OrWhere(BuildScalarQuery(query), value);
    public SqliteQueryBuilder OrWhere(Action<SqliteQueryBuilder> query, string comparison, object? value) => OrWhere(BuildScalarQuery(query), comparison, value);
    public SqliteQueryBuilder WhereSubquery(string column, Action<SqliteQueryBuilder> query) => Where(column, "=", BuildScalarQuery(query));
    public SqliteQueryBuilder WhereSubquery(string column, string comparison, Action<SqliteQueryBuilder> query) => Where(column, comparison, BuildScalarQuery(query));
    public SqliteQueryBuilder OrWhereSubquery(string column, Action<SqliteQueryBuilder> query) => OrWhere(column, "=", BuildScalarQuery(query));
    public SqliteQueryBuilder OrWhereSubquery(string column, string comparison, Action<SqliteQueryBuilder> query) => OrWhere(column, comparison, BuildScalarQuery(query));

    private static SqliteQueryBuilder BuildScalarQuery(Action<SqliteQueryBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure); var query = new SqliteQueryBuilder(); configure(query); return query;
    }
    private object? PrepareScalarValue(object? value)
    {
        if (value is ISqlSubquerySource source) value = source.ToBase();
        if (value is Action<SqliteQueryBuilder> configure) value = BuildScalarQuery(configure);
        return value is SqliteQueryBuilder query ? new SqlExpression("(" + ImportSubquery(query, query.ToSql()) + ")") : value;
    }
    private SqliteQueryBuilder AddScalarComparison(string conjunction, SqliteQueryBuilder query, string comparison, object? value, bool negate = false)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (comparison != "<=>") ValidateComparison(comparison);
        return AddExpressionComparison(conjunction, new SqlExpression("(" + ImportSubquery(query, query.ToSql()) + ")"), comparison, value, negate);
    }
    private SqliteQueryBuilder AddExpressionComparison(string conjunction, ISqlExpression expression, string comparison, object? value, bool negate = false)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (expression is ISqlConditionExpression condition) return AddConditionExpression(conjunction, condition, negate);
        if (comparison != "<=>") ValidateComparison(comparison);
        var predicate = CompileSqlComparison(SqlExpressionText.Capture(expression), comparison, PrepareScalarValue(value), Bind);
        AddPredicate(conjunction, negate ? "not " + predicate : predicate);
        return this;
    }
}
