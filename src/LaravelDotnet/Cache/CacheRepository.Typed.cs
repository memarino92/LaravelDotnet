using LaravelDotnet.Support;
using System.Globalization;

namespace LaravelDotnet.Cache;

public sealed partial class CacheRepository
{
    public long Integer(string key, long? fallback = null)
    {
        var value = Get(key, fallback);
        var text = CacheNumericText(value);
        return text is not null && PhpNumber.IsFilterInteger(text)
            ? long.Parse(text, CultureInfo.InvariantCulture) : throw WrongType(key, "an integer", value);
    }

    public double Float(string key, double? fallback = null)
    {
        var value = Get(key, fallback);
        if (value is double number) return number;
        if (value is float single) return single;
        return CacheNumericText(value) is { } text && PhpNumber.TryFilterFloat(text, out var parsed)
            ? parsed : throw WrongType(key, "a float", value);
    }

    private static string? CacheNumericText(object? value) => value switch
    {
        true => "1",
        string text => PhpNumber.TrimFilter(text),
        double number => PhpNumber.FloatText(number),
        float number => PhpNumber.FloatText(number),
        sbyte or byte or short or ushort or int or uint or long or ulong or decimal =>
            Convert.ToString(value, CultureInfo.InvariantCulture),
        _ => null
    };

    public string String(string key, string? fallback = null)
    {
        var value = Get(key, fallback);
        return value as string ?? throw WrongType(key, "a string", value);
    }

    public bool Boolean(string key, bool? fallback = null)
    {
        var value = Get(key, fallback);
        return value is bool flag ? flag : throw WrongType(key, "a boolean", value);
    }

    public Dictionary<string, object?> Array(string key, object? fallback = null)
    {
        var value = Get(key, fallback);
        return Arr.Accessible(value) ? Arr.Wrap(value) : throw WrongType(key, "an array", value);
    }

    private static ArgumentException WrongType(string key, string expected, object? value) =>
        new($"Cache value for key [{key}] must be {expected}, {value?.GetType().Name ?? "null"} given.");
}
