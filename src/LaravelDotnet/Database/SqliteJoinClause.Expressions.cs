namespace LaravelDotnet.Database;

public sealed partial class SqliteJoinClause
{
    public SqliteJoinClause On(object first, object second) => On(first, "=", second);
    public SqliteJoinClause On(object first, string comparison, object second) => Append("and", SqliteQueryBuilder.CompileColumnComparison(first, comparison, second));
    public SqliteJoinClause OrOn(object first, object second) => OrOn(first, "=", second);
    public SqliteJoinClause OrOn(object first, string comparison, object second) => Append("or", SqliteQueryBuilder.CompileColumnComparison(first, comparison, second));

    public SqliteJoinClause Where(ISqlExpression column, object? value) => Where(column, "=", value);
    public SqliteJoinClause Where(ISqlExpression column, string comparison, object? value) => AddExpressionComparison("and", column, comparison, value);
    public SqliteJoinClause OrWhere(ISqlExpression column, object? value) => OrWhere(column, "=", value);
    public SqliteJoinClause OrWhere(ISqlExpression column, string comparison, object? value) => AddExpressionComparison("or", column, comparison, value);
    public SqliteJoinClause Where(ISqlConditionExpression condition) => Append("and", SqlExpressionText.Capture(condition));
    public SqliteJoinClause OrWhere(ISqlConditionExpression condition) => Append("or", SqlExpressionText.Capture(condition));

    private SqliteJoinClause AddExpressionComparison(string conjunction, ISqlExpression column, string comparison, object? value)
    {
        if (column is ISqlConditionExpression condition) return Append(conjunction, SqlExpressionText.Capture(condition));
        return Append(conjunction, SqliteQueryBuilder.CompileSqlComparison(SqlExpressionText.Capture(column), comparison, value, Bind));
    }

    public SqliteJoinClause WhereNull(ISqlExpression column) => Append("and", SqlExpressionText.Capture(column) + " is null");
    public SqliteJoinClause WhereNotNull(ISqlExpression column) => Append("and", SqlExpressionText.Capture(column) + " is not null");
    public SqliteJoinClause OrWhereNull(ISqlExpression column) => Append("or", SqlExpressionText.Capture(column) + " is null");
    public SqliteJoinClause OrWhereNotNull(ISqlExpression column) => Append("or", SqlExpressionText.Capture(column) + " is not null");

    public SqliteJoinClause WhereIn<T>(ISqlExpression column, IEnumerable<T> values) => Append("and", SqliteQueryBuilder.CompileMembershipSql(SqlExpressionText.Capture(column), values, false, Bind));
    public SqliteJoinClause WhereNotIn<T>(ISqlExpression column, IEnumerable<T> values) => Append("and", SqliteQueryBuilder.CompileMembershipSql(SqlExpressionText.Capture(column), values, true, Bind));
    public SqliteJoinClause OrWhereIn<T>(ISqlExpression column, IEnumerable<T> values) => Append("or", SqliteQueryBuilder.CompileMembershipSql(SqlExpressionText.Capture(column), values, false, Bind));
    public SqliteJoinClause OrWhereNotIn<T>(ISqlExpression column, IEnumerable<T> values) => Append("or", SqliteQueryBuilder.CompileMembershipSql(SqlExpressionText.Capture(column), values, true, Bind));
}
