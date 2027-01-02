namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder Where(ISqlExpression expression, object? value) => Where(expression, "=", value);
    public SqliteQueryBuilder Where(ISqlExpression expression, string comparison, object? value) => AddExpressionComparison("and", expression, comparison, value);
    public SqliteQueryBuilder OrWhere(ISqlExpression expression, object? value) => OrWhere(expression, "=", value);
    public SqliteQueryBuilder OrWhere(ISqlExpression expression, string comparison, object? value) => AddExpressionComparison("or", expression, comparison, value);
    public SqliteQueryBuilder SelectExpression(ISqlExpression expression, string alias) => SelectExpression(SqlExpressionText.Capture(expression), alias);
    public SqliteQueryBuilder OrderBy(ISqlExpression expression, string direction = "asc")
    {
        ArgumentNullException.ThrowIfNull(expression);
        var normalized = direction?.ToLowerInvariant();
        if (normalized is not ("asc" or "desc")) throw new ArgumentException("Order direction must be asc or desc.", nameof(direction));
        (HasUnions ? unionOrders : orders).Add(("", SqlExpressionText.Capture(expression) + " " + normalized));
        return this;
    }
    public SqliteQueryBuilder OrderByDesc(ISqlExpression expression) => OrderBy(expression, "desc");
}
