namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereIn<T>(ISqlExpression column, IEnumerable<T> values) =>
        AddExpressionMembership("and", column, values, false);
    public SqliteQueryBuilder WhereIn(ISqlExpression column, SqliteQueryBuilder query) =>
        AddSubqueryMembershipSql("and", SqlExpressionText.Capture(column), query, false);
    public SqliteQueryBuilder WhereIn(ISqlExpression column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqlExpressionText.Capture(column);
        return AddSubqueryMembershipSql("and", identifier, BuildScalarQuery(configure), false);
    }
    public SqliteQueryBuilder WhereNotIn<T>(ISqlExpression column, IEnumerable<T> values) =>
        AddExpressionMembership("and", column, values, true);
    public SqliteQueryBuilder WhereNotIn(ISqlExpression column, SqliteQueryBuilder query) =>
        AddSubqueryMembershipSql("and", SqlExpressionText.Capture(column), query, true);
    public SqliteQueryBuilder WhereNotIn(ISqlExpression column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqlExpressionText.Capture(column);
        return AddSubqueryMembershipSql("and", identifier, BuildScalarQuery(configure), true);
    }
    public SqliteQueryBuilder OrWhereIn<T>(ISqlExpression column, IEnumerable<T> values) =>
        AddExpressionMembership("or", column, values, false);
    public SqliteQueryBuilder OrWhereIn(ISqlExpression column, SqliteQueryBuilder query) =>
        AddSubqueryMembershipSql("or", SqlExpressionText.Capture(column), query, false);
    public SqliteQueryBuilder OrWhereIn(ISqlExpression column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqlExpressionText.Capture(column);
        return AddSubqueryMembershipSql("or", identifier, BuildScalarQuery(configure), false);
    }
    public SqliteQueryBuilder OrWhereNotIn<T>(ISqlExpression column, IEnumerable<T> values) =>
        AddExpressionMembership("or", column, values, true);
    public SqliteQueryBuilder OrWhereNotIn(ISqlExpression column, SqliteQueryBuilder query) =>
        AddSubqueryMembershipSql("or", SqlExpressionText.Capture(column), query, true);
    public SqliteQueryBuilder OrWhereNotIn(ISqlExpression column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqlExpressionText.Capture(column);
        return AddSubqueryMembershipSql("or", identifier, BuildScalarQuery(configure), true);
    }
    public SqliteQueryBuilder WhereIntegerInRaw<T>(ISqlExpression column, IEnumerable<T> values) =>
        AddIntegerMembershipSql("and", SqlExpressionText.Capture(column), values, false);
    public SqliteQueryBuilder WhereIntegerNotInRaw<T>(ISqlExpression column, IEnumerable<T> values) =>
        AddIntegerMembershipSql("and", SqlExpressionText.Capture(column), values, true);
    public SqliteQueryBuilder OrWhereIntegerInRaw<T>(ISqlExpression column, IEnumerable<T> values) =>
        AddIntegerMembershipSql("or", SqlExpressionText.Capture(column), values, false);
    public SqliteQueryBuilder OrWhereIntegerNotInRaw<T>(ISqlExpression column, IEnumerable<T> values) =>
        AddIntegerMembershipSql("or", SqlExpressionText.Capture(column), values, true);

    private SqliteQueryBuilder AddExpressionMembership<T>(string conjunction, ISqlExpression column, IEnumerable<T> values, bool negate)
    {
        AddPredicate(conjunction, CompileMembershipSql(SqlExpressionText.Capture(column), values, negate, Bind));
        return this;
    }
}
