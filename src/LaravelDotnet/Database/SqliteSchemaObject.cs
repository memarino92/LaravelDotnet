namespace LaravelDotnet.Database;

public sealed record SqliteSchemaObject(string Name, string Schema, string? Definition = null);
