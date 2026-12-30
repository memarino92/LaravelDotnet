namespace LaravelDotnet.Database;

public sealed record SqliteIndex(string Name, IReadOnlyList<string> Columns, bool Unique, bool Primary);
