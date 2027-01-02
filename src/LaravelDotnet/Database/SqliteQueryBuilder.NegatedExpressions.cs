namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereNot(ISqlExpression column, object? value) =>
        AddExpressionComparison("and", column, "=", value, true);
    public SqliteQueryBuilder WhereNot(ISqlExpression column, string comparison, object? value) =>
        AddExpressionComparison("and", column, comparison, value, true);
    public SqliteQueryBuilder WhereNot(SqliteQueryBuilder query, object? value) =>
        AddScalarComparison("and", query, "=", value, true);
    public SqliteQueryBuilder WhereNot(SqliteQueryBuilder query, string comparison, object? value) =>
        AddScalarComparison("and", query, comparison, value, true);
    public SqliteQueryBuilder WhereNot(Action<SqliteQueryBuilder> configure, object? value) =>
        AddScalarComparison("and", BuildScalarQuery(configure), "=", value, true);
    public SqliteQueryBuilder WhereNot(Action<SqliteQueryBuilder> configure, string comparison, object? value) =>
        AddScalarComparison("and", BuildScalarQuery(configure), comparison, value, true);
    public SqliteQueryBuilder WhereNot(ISqlConditionExpression condition) => AddConditionExpression("and", condition, true);
    public SqliteQueryBuilder OrWhereNot(ISqlExpression column, object? value) =>
        AddExpressionComparison("or", column, "=", value, true);
    public SqliteQueryBuilder OrWhereNot(ISqlExpression column, string comparison, object? value) =>
        AddExpressionComparison("or", column, comparison, value, true);
    public SqliteQueryBuilder OrWhereNot(SqliteQueryBuilder query, object? value) =>
        AddScalarComparison("or", query, "=", value, true);
    public SqliteQueryBuilder OrWhereNot(SqliteQueryBuilder query, string comparison, object? value) =>
        AddScalarComparison("or", query, comparison, value, true);
    public SqliteQueryBuilder OrWhereNot(Action<SqliteQueryBuilder> configure, object? value) =>
        AddScalarComparison("or", BuildScalarQuery(configure), "=", value, true);
    public SqliteQueryBuilder OrWhereNot(Action<SqliteQueryBuilder> configure, string comparison, object? value) =>
        AddScalarComparison("or", BuildScalarQuery(configure), comparison, value, true);
    public SqliteQueryBuilder OrWhereNot(ISqlConditionExpression condition) => AddConditionExpression("or", condition, true);
}
