namespace LaravelDotnet.Database;

public sealed record SqliteColumn(string Name, string Type, bool Nullable, string? Default,
    int PrimaryKeyPosition, string? Generation)
{
    public string TypeName => Type.Split('(', 2)[0];
}
