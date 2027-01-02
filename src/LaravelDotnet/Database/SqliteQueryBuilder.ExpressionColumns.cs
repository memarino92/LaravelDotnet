namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereRowValues(IEnumerable<object> columns, string comparison, IEnumerable<object?> values) =>
        AddRowValues("and", columns, comparison, values);
    public SqliteQueryBuilder OrWhereRowValues(IEnumerable<object> columns, string comparison, IEnumerable<object?> values) =>
        AddRowValues("or", columns, comparison, values);

    public SqliteQueryBuilder WhereColumn(object first, object second) => WhereColumn(first, "=", second);
    public SqliteQueryBuilder WhereColumn(object first, string comparison, object second) => AddExpressionColumnComparison("and", first, comparison, second);
    public SqliteQueryBuilder WhereBetween(ISqlExpression column, object? lower, object? upper) => AddRange("and", column, "between", lower, upper);
    public SqliteQueryBuilder WhereNull(ISqlExpression column) => AddExpressionNulls("and", "is null", [column]);
    public SqliteQueryBuilder WhereNull(IEnumerable<ISqlExpression> columns) => AddExpressionNulls("and", "is null", columns);
    public SqliteQueryBuilder WhereNotBetween(ISqlExpression column, object? lower, object? upper) => AddRange("and", column, "not between", lower, upper);
    public SqliteQueryBuilder WhereNotNull(ISqlExpression column) => AddExpressionNulls("and", "is not null", [column]);
    public SqliteQueryBuilder WhereNotNull(IEnumerable<ISqlExpression> columns) => AddExpressionNulls("and", "is not null", columns);
    public SqliteQueryBuilder OrWhereColumn(object first, object second) => OrWhereColumn(first, "=", second);
    public SqliteQueryBuilder OrWhereColumn(object first, string comparison, object second) => AddExpressionColumnComparison("or", first, comparison, second);
    public SqliteQueryBuilder OrWhereBetween(ISqlExpression column, object? lower, object? upper) => AddRange("or", column, "between", lower, upper);
    public SqliteQueryBuilder OrWhereNull(ISqlExpression column) => AddExpressionNulls("or", "is null", [column]);
    public SqliteQueryBuilder OrWhereNull(IEnumerable<ISqlExpression> columns) => AddExpressionNulls("or", "is null", columns);
    public SqliteQueryBuilder OrWhereNotBetween(ISqlExpression column, object? lower, object? upper) => AddRange("or", column, "not between", lower, upper);
    public SqliteQueryBuilder OrWhereNotNull(ISqlExpression column) => AddExpressionNulls("or", "is not null", [column]);
    public SqliteQueryBuilder OrWhereNotNull(IEnumerable<ISqlExpression> columns) => AddExpressionNulls("or", "is not null", columns);
    public SqliteQueryBuilder Having(ISqlExpression column, object? value) => Having(column, "=", value);
    public SqliteQueryBuilder Having(ISqlExpression column, string comparison, object? value) => AddExpressionHaving("and", column, comparison, value);
    public SqliteQueryBuilder HavingNull(ISqlExpression column) => AddHavingCondition("and", SqlExpressionText.Capture(column) + " is null");
    public SqliteQueryBuilder HavingBetween(ISqlExpression column, params object?[] bounds) => AddHavingBetween("and", column, bounds);
    public SqliteQueryBuilder HavingNotNull(ISqlExpression column) => AddHavingCondition("and", SqlExpressionText.Capture(column) + " is not null");
    public SqliteQueryBuilder HavingNotBetween(ISqlExpression column, params object?[] bounds) => AddHavingBetween("and", column, bounds, true);
    public SqliteQueryBuilder OrHaving(ISqlExpression column, object? value) => OrHaving(column, "=", value);
    public SqliteQueryBuilder OrHaving(ISqlExpression column, string comparison, object? value) => AddExpressionHaving("or", column, comparison, value);
    public SqliteQueryBuilder OrHavingNull(ISqlExpression column) => AddHavingCondition("or", SqlExpressionText.Capture(column) + " is null");
    public SqliteQueryBuilder OrHavingBetween(ISqlExpression column, params object?[] bounds) => AddHavingBetween("or", column, bounds);
    public SqliteQueryBuilder OrHavingNotNull(ISqlExpression column) => AddHavingCondition("or", SqlExpressionText.Capture(column) + " is not null");
    public SqliteQueryBuilder OrHavingNotBetween(ISqlExpression column, params object?[] bounds) => AddHavingBetween("or", column, bounds, true);
    public SqliteQueryBuilder GroupBy(ISqlExpression column) => GroupBy(new[] { column });
    public SqliteQueryBuilder GroupBy(IEnumerable<ISqlExpression> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var expressions = columns.Select(SqlExpressionText.Capture).ToArray();
        groups.AddRange(expressions); return this;
    }

    private SqliteQueryBuilder AddExpressionColumnComparison(string conjunction, object first, string comparison, object second)
    {
        AddPredicate(conjunction, CompileColumnComparison(first, comparison, second));
        return this;
    }

    internal static string CompileColumnComparison(object first, string comparison, object second)
    {
        ValidateComparison(comparison);
        return WrapRangeOperand(first) + " " + comparison + " " + WrapRangeOperand(second);
    }

    private SqliteQueryBuilder AddExpressionNulls(string conjunction, string comparison, IEnumerable<ISqlExpression> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var expressions = columns.Select(SqlExpressionText.Capture).ToArray();
        foreach (var expression in expressions) AddPredicate(conjunction, expression + " " + comparison);
        return this;
    }

    private SqliteQueryBuilder AddExpressionHaving(string conjunction, ISqlExpression column, string comparison, object? value)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column is ISqlConditionExpression condition) return AddHavingCondition(conjunction, CaptureConditionExpression(condition));
        ValidateComparisonOperand(comparison, value);
        return AddHavingCondition(conjunction, SqlExpressionText.Capture(column) + " " + comparison + " " + BindHaving(value));
    }
}
