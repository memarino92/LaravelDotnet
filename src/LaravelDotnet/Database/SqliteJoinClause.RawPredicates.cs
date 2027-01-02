namespace LaravelDotnet.Database;

public sealed partial class SqliteJoinClause
{
    public SqliteJoinClause WhereRaw(string sql, params object?[] values) => Append("and", SqliteQueryBuilder.BindRaw(sql, values, Bind));
    public SqliteJoinClause OrWhereRaw(string sql, params object?[] values) => Append("or", SqliteQueryBuilder.BindRaw(sql, values, Bind));
    public SqliteJoinClause WhereRaw(ISqlExpression sql, params object?[] values) => WhereRaw(SqlExpressionText.Capture(sql), values);
    public SqliteJoinClause OrWhereRaw(ISqlExpression sql, params object?[] values) => OrWhereRaw(SqlExpressionText.Capture(sql), values);
}
