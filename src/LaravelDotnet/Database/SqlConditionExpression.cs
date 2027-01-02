namespace LaravelDotnet.Database;

public sealed class SqlConditionExpression : ISqlConditionExpression
{
    public SqlConditionExpression(string sql)
    {
        ArgumentException.ThrowIfNullOrEmpty(sql);
        Sql = sql;
    }

    public string Sql { get; }
}
