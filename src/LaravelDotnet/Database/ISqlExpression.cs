namespace LaravelDotnet.Database;

/// <summary>A trusted SQL value fragment with stable text.</summary>
public interface ISqlExpression
{
    string Sql { get; }
}

internal static class SqlExpressionText
{
    internal static string Capture(ISqlExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var sql = expression.Sql;
        ArgumentException.ThrowIfNullOrEmpty(sql);
        return sql;
    }
}
