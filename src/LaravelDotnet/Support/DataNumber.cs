using System.Collections;
using System.Globalization;
using System.Numerics;

namespace LaravelDotnet.Support;

internal static class DataNumber
{
    internal static long? Integer(object? field, long? fallback, bool strict)
    {
        var value = Normalize(field);
        if (value is long integer) return integer;
        if (strict && (value is bool || FilterText(value) is not { } text || !PhpNumber.IsFilterInteger(text)))
            return fallback;
        if (value is string source)
        {
            var prefix = PhpNumber.NumericPrefix().Match(source);
            if (!prefix.Success) return 0;
            if (long.TryParse(prefix.ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var exact))
                return exact;
            var number = double.Parse(prefix.ValueSpan, CultureInfo.InvariantCulture);
            return double.IsFinite(number) ? long.CreateSaturating(number) : 0;
        }
        // On a 64-bit PHP runtime, casting a native float to int wraps modulo 2^64.
        if (value is double native && double.IsFinite(native))
            return long.CreateTruncating(new BigInteger(native));
        return ScalarCount(value);
    }

    internal static double? Float(object? field, double? fallback, bool strict)
    {
        var value = Normalize(field);
        if (value is long integer) return integer;
        if (value is double native) return strict && !double.IsFinite(native) ? fallback : native;
        if (value is not string text) return strict ? fallback : ScalarCount(value);
        if (strict) return PhpNumber.TryFilterFloat(text, out var filtered) ? filtered : fallback;
        var prefix = PhpNumber.NumericPrefix().Match(text);
        return prefix.Success ? double.Parse(prefix.ValueSpan, CultureInfo.InvariantCulture) : 0;
    }

    private static object? Normalize(object? value) => value switch
    {
        byte or sbyte or short or ushort or int or uint => Convert.ToInt64(value, CultureInfo.InvariantCulture),
        ulong unsigned when unsigned <= long.MaxValue => (long)unsigned,
        ulong or decimal or float => Convert.ToDouble(value, CultureInfo.InvariantCulture),
        _ => value
    };

    private static int ScalarCount(object? value) =>
        value is true || value is ICollection { Count: > 0 } ? 1 : 0;

    private static string? FilterText(object? value) => value switch
    {
        string text => PhpNumber.TrimFilter(text),
        bool flag => flag ? "1" : "",
        long number => number.ToString(CultureInfo.InvariantCulture),
        double number => number.ToString("G14", CultureInfo.InvariantCulture),
        _ => null
    };
}
