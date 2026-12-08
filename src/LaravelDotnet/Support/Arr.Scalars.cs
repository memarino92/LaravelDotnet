namespace LaravelDotnet.Support;

public static partial class Arr
{
    public static string String(object? items, string? key, string? fallback = null)
    {
        var value = Get(items, key, fallback);
        return value as string ?? throw WrongType(key, "a string", value);
    }

    public static bool Boolean(object? items, string? key, bool? fallback = null)
    {
        var value = Get(items, key, fallback);
        return value is bool flag ? flag : throw WrongType(key, "a boolean", value);
    }

    public static long Integer(object? items, string? key, long? fallback = null) => Get(items, key, fallback) switch
    {
        sbyte n => n, byte n => n, short n => n, ushort n => n, int n => n, uint n => n, long n => n,
        ulong n when n <= long.MaxValue => (long)n,
        var other => throw WrongType(key, "an integer", other)
    };

    public static double Float(object? items, string? key, double? fallback = null) => Get(items, key, fallback) switch
    {
        double n => n,
        float n => n,
        var other => throw WrongType(key, "a float", other)
    };

    private static ArgumentException WrongType(string? key, string expected, object? value) =>
        new($"Array value for key [{key}] must be {expected}, {value?.GetType().Name ?? "null"} found.");
}
