namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereLike(ISqlExpression column, string pattern, bool caseSensitive = false) =>
        AddPatternSql("and", SqlExpressionText.Capture(column), pattern, caseSensitive, false);
    public SqliteQueryBuilder OrWhereLike(ISqlExpression column, string pattern, bool caseSensitive = false) =>
        AddPatternSql("or", SqlExpressionText.Capture(column), pattern, caseSensitive, false);
    public SqliteQueryBuilder WhereNotLike(ISqlExpression column, string pattern, bool caseSensitive = false) =>
        AddPatternSql("and", SqlExpressionText.Capture(column), pattern, caseSensitive, true);
    public SqliteQueryBuilder OrWhereNotLike(ISqlExpression column, string pattern, bool caseSensitive = false) =>
        AddPatternSql("or", SqlExpressionText.Capture(column), pattern, caseSensitive, true);
}
