namespace LaravelDotnet.Database;

public sealed record SqliteForeignKey(IReadOnlyList<string> Columns, string ForeignTable,
    IReadOnlyList<string?> ForeignColumns, string OnUpdate, string OnDelete)
{
    public string? Name => null;
    public string? ForeignSchema => null;
}
