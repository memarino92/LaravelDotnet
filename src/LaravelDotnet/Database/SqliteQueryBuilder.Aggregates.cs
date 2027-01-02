using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    private static string WrapAggregateOperand(object column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return WrapRangeOperand(column);
    }

    public long Count(DbConnection connection, ISqlExpression column, DbTransaction? transaction = null)
    {
        var captured = new SqlExpression(SqlExpressionText.Capture(column));
        return Convert.ToInt64(Aggregate(connection, "count", captured, transaction));
    }
    public object Sum(DbConnection connection, ISqlExpression column, DbTransaction? transaction = null)
    {
        var captured = new SqlExpression(SqlExpressionText.Capture(column));
        return Aggregate(connection, "sum", captured, transaction) ?? 0L;
    }
    public double? Average(DbConnection connection, ISqlExpression column, DbTransaction? transaction = null)
    {
        var captured = new SqlExpression(SqlExpressionText.Capture(column));
        return Aggregate(connection, "avg", captured, transaction) is { } value ? Convert.ToDouble(value) : null;
    }
    public object? Min(DbConnection connection, ISqlExpression column, DbTransaction? transaction = null)
    {
        var captured = new SqlExpression(SqlExpressionText.Capture(column));
        return Aggregate(connection, "min", captured, transaction);
    }
    public object? Max(DbConnection connection, ISqlExpression column, DbTransaction? transaction = null)
    {
        var captured = new SqlExpression(SqlExpressionText.Capture(column));
        return Aggregate(connection, "max", captured, transaction);
    }
    public double? Avg(DbConnection connection, string column, DbTransaction? transaction = null) => Average(connection, column, transaction);
    public double? Avg(DbConnection connection, ISqlExpression column, DbTransaction? transaction = null) => Average(connection, column, transaction);
}
