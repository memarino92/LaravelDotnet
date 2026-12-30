namespace LaravelDotnet.Support;

public static partial class Str
{
    private static readonly UlidGenerator ulidGenerator = new();

    public static string Ulid(DateTimeOffset? timestamp = null) => ulidGenerator.Generate(timestamp);
}
