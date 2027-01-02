namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereAll(IEnumerable<object> columns, object? value) => WhereAll(columns, "=", value);
    public SqliteQueryBuilder WhereAll(IEnumerable<object> columns, string comparison, object? value) =>
        AddMixedColumnWhere(columns, comparison, value, "and", false, "and");

    public SqliteQueryBuilder WhereAny(IEnumerable<object> columns, object? value) => WhereAny(columns, "=", value);
    public SqliteQueryBuilder WhereAny(IEnumerable<object> columns, string comparison, object? value) =>
        AddMixedColumnWhere(columns, comparison, value, "or", false, "and");

    public SqliteQueryBuilder WhereNone(IEnumerable<object> columns, object? value) => WhereNone(columns, "=", value);
    public SqliteQueryBuilder WhereNone(IEnumerable<object> columns, string comparison, object? value) =>
        AddMixedColumnWhere(columns, comparison, value, "or", true, "and");

    public SqliteQueryBuilder OrWhereAll(IEnumerable<object> columns, object? value) => OrWhereAll(columns, "=", value);
    public SqliteQueryBuilder OrWhereAll(IEnumerable<object> columns, string comparison, object? value) =>
        AddMixedColumnWhere(columns, comparison, value, "and", false, "or");

    public SqliteQueryBuilder OrWhereAny(IEnumerable<object> columns, object? value) => OrWhereAny(columns, "=", value);
    public SqliteQueryBuilder OrWhereAny(IEnumerable<object> columns, string comparison, object? value) =>
        AddMixedColumnWhere(columns, comparison, value, "or", false, "or");

    public SqliteQueryBuilder OrWhereNone(IEnumerable<object> columns, object? value) => OrWhereNone(columns, "=", value);
    public SqliteQueryBuilder OrWhereNone(IEnumerable<object> columns, string comparison, object? value) =>
        AddMixedColumnWhere(columns, comparison, value, "or", true, "or");

    private SqliteQueryBuilder AddMixedColumnWhere(IEnumerable<object> columns, string comparison, object? value, string conjunction, bool negate, string outerConjunction)
    {
        ArgumentNullException.ThrowIfNull(columns);
        // Capture expressions and validate the entire list before running callbacks or importing bindings.
        var snapshot = columns.Select(column => column switch
        {
            string name when !string.IsNullOrEmpty(name) => (object)name,
            ISqlConditionExpression condition => new SqlConditionExpression(CaptureConditionExpression(condition)),
            ISqlExpression expression => new SqlExpression(SqlExpressionText.Capture(expression)),
            Action<SqliteQueryBuilder> callback => callback,
            _ => throw new ArgumentException("Expected a column, SQL expression or scalar query callback.", nameof(columns))
        }).ToArray();
        return AddNestedWhere(outerConjunction, group =>
        {
            foreach (var column in snapshot)
            {
                switch (column)
                {
                    case string name: group.AddValueComparison(conjunction, name, comparison, value); break;
                    case ISqlExpression expression: group.AddExpressionComparison(conjunction, expression, comparison, value); break;
                    case Action<SqliteQueryBuilder> callback: group.AddScalarComparison(conjunction, BuildScalarQuery(callback), comparison, value); break;
                }
            }
        }, negate);
    }
}
