namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereRaw(ISqlExpression sql, params object?[] values) => WhereRaw(SqlExpressionText.Capture(sql), values);
    public SqliteQueryBuilder OrWhereRaw(ISqlExpression sql, params object?[] values) => OrWhereRaw(SqlExpressionText.Capture(sql), values);
}
