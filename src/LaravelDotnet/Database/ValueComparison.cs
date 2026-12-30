namespace LaravelDotnet.Database;

public readonly record struct ValueComparison(string Column, string Operator, object? Value)
{
    public ValueComparison(string column, object? value) : this(column, "=", value) { }
}
