namespace LaravelDotnet.Database;

public sealed record MigrationStarted(Migration Migration, string Method, string Name);
public sealed record MigrationEnded(Migration Migration, string Method, string Name, double DurationMilliseconds);
