namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereDate(ISqlExpression column, object value) =>
        AddDateComparison("and", column, "=", value);
    public SqliteQueryBuilder WhereDate(ISqlExpression column, string comparison, object value) =>
        AddDateComparison("and", column, comparison, value);
    public SqliteQueryBuilder OrWhereDate(ISqlExpression column, object value) =>
        AddDateComparison("or", column, "=", value);
    public SqliteQueryBuilder OrWhereDate(ISqlExpression column, string comparison, object value) =>
        AddDateComparison("or", column, comparison, value);
    public SqliteQueryBuilder WhereTime(ISqlExpression column, object value) =>
        AddTimeComparison("and", column, "=", value);
    public SqliteQueryBuilder WhereTime(ISqlExpression column, string comparison, object value) =>
        AddTimeComparison("and", column, comparison, value);
    public SqliteQueryBuilder OrWhereTime(ISqlExpression column, object value) =>
        AddTimeComparison("or", column, "=", value);
    public SqliteQueryBuilder OrWhereTime(ISqlExpression column, string comparison, object value) =>
        AddTimeComparison("or", column, comparison, value);
    public SqliteQueryBuilder WhereDay(ISqlExpression column, object value) =>
        AddCalendarPart("and", column, "=", "%d", "dd", value);
    public SqliteQueryBuilder WhereDay(ISqlExpression column, string comparison, object value) =>
        AddCalendarPart("and", column, comparison, "%d", "dd", value);
    public SqliteQueryBuilder OrWhereDay(ISqlExpression column, object value) =>
        AddCalendarPart("or", column, "=", "%d", "dd", value);
    public SqliteQueryBuilder OrWhereDay(ISqlExpression column, string comparison, object value) =>
        AddCalendarPart("or", column, comparison, "%d", "dd", value);
    public SqliteQueryBuilder WhereMonth(ISqlExpression column, object value) =>
        AddCalendarPart("and", column, "=", "%m", "MM", value);
    public SqliteQueryBuilder WhereMonth(ISqlExpression column, string comparison, object value) =>
        AddCalendarPart("and", column, comparison, "%m", "MM", value);
    public SqliteQueryBuilder OrWhereMonth(ISqlExpression column, object value) =>
        AddCalendarPart("or", column, "=", "%m", "MM", value);
    public SqliteQueryBuilder OrWhereMonth(ISqlExpression column, string comparison, object value) =>
        AddCalendarPart("or", column, comparison, "%m", "MM", value);
    public SqliteQueryBuilder WhereYear(ISqlExpression column, object value) =>
        AddCalendarPart("and", column, "=", "%Y", "yyyy", value);
    public SqliteQueryBuilder WhereYear(ISqlExpression column, string comparison, object value) =>
        AddCalendarPart("and", column, comparison, "%Y", "yyyy", value);
    public SqliteQueryBuilder OrWhereYear(ISqlExpression column, object value) =>
        AddCalendarPart("or", column, "=", "%Y", "yyyy", value);
    public SqliteQueryBuilder OrWhereYear(ISqlExpression column, string comparison, object value) =>
        AddCalendarPart("or", column, comparison, "%Y", "yyyy", value);
}
