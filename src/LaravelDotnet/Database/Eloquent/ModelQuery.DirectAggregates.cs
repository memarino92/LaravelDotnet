namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public long Count(string column)
    {
        ApplyScopes();
        return QueryBuilder.Count(connection, column, transaction);
    }
    public long Count(ISqlExpression column)
    {
        ApplyScopes();
        return QueryBuilder.Count(connection, column, transaction);
    }
    public object Sum(string column)
    {
        ApplyScopes();
        return QueryBuilder.Sum(connection, column, transaction);
    }
    public object Sum(ISqlExpression column)
    {
        ApplyScopes();
        return QueryBuilder.Sum(connection, column, transaction);
    }
    public double? Average(string column)
    {
        ApplyScopes();
        return QueryBuilder.Average(connection, column, transaction);
    }
    public double? Average(ISqlExpression column)
    {
        ApplyScopes();
        return QueryBuilder.Average(connection, column, transaction);
    }
    public double? Avg(string column)
    {
        ApplyScopes();
        return QueryBuilder.Avg(connection, column, transaction);
    }
    public double? Avg(ISqlExpression column)
    {
        ApplyScopes();
        return QueryBuilder.Avg(connection, column, transaction);
    }
    public object? Min(string column)
    {
        ApplyScopes();
        return QueryBuilder.Min(connection, column, transaction);
    }
    public object? Min(ISqlExpression column)
    {
        ApplyScopes();
        return QueryBuilder.Min(connection, column, transaction);
    }
    public object? Max(string column)
    {
        ApplyScopes();
        return QueryBuilder.Max(connection, column, transaction);
    }
    public object? Max(ISqlExpression column)
    {
        ApplyScopes();
        return QueryBuilder.Max(connection, column, transaction);
    }
}
