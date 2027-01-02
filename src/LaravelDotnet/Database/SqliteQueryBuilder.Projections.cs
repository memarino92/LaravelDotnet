namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder SelectSub(Action<SqliteQueryBuilder> configure, string alias) => SelectSub(BuildScalarQuery(configure), alias);

    public SqliteQueryBuilder SelectExpression(string expression, string alias)
    {
        ArgumentException.ThrowIfNullOrEmpty(expression);
        ArgumentException.ThrowIfNullOrEmpty(alias);
        columns ??= [];
        columns.Add("(" + expression + ") as " + Quote(alias));
        return this;
    }

    public SqliteQueryBuilder SelectExpression(SqlExpression expression, string alias)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return SelectExpression(expression.Sql, alias);
    }
}
