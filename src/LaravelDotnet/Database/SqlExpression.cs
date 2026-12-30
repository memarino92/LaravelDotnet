namespace LaravelDotnet.Database;

public sealed class SqlExpression
{
    public SqlExpression(string sql)
    {
        ArgumentException.ThrowIfNullOrEmpty(sql);
        Sql = sql;
    }

    public string Sql { get; }
}
