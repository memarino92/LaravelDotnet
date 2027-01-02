namespace LaravelDotnet.Database;

public sealed class SqlExpression : ISqlExpression
{
    public SqlExpression(string sql)
    {
        ArgumentException.ThrowIfNullOrEmpty(sql);
        Sql = sql;
    }

    public string Sql { get; }
}
