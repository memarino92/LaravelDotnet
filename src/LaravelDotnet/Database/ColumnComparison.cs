namespace LaravelDotnet.Database;

public readonly record struct ColumnComparison(string First, string Operator, string Second)
{
    public ColumnComparison(string first, string second) : this(first, "=", second) { }
}
