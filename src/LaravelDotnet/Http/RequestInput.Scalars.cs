using System.Collections;
using System.Globalization;
using System.Numerics;
using LaravelDotnet.Support;

namespace LaravelDotnet.Http;

public sealed partial class RequestInput
{
    public string String(string key, string? fallback = null, bool strict = false) => Input(key, fallback) switch
    {
        string text => text,
        long number => number.ToString(CultureInfo.InvariantCulture),
        double number => PhpNumber.FloatText(number),
        _ when strict => fallback ?? "",
        true => "1",
        null or false => "",
        _ => "Array"
    };

    public string Str(string key, string? fallback = null, bool strict = false) => String(key, fallback, strict);

    public Guid? Uuid(string key)
    {
        if (EmptyInput(key)) return null;
        var digits = Support.Str.UuidDigits(Input(key)) ?? throw new FormatException($"The input field '{key}' is not a UUID.");
        return Guid.ParseExact(digits, "N");
    }

    public Ulid? Ulid(string key)
    {
        if (EmptyInput(key)) return null;
        return Input(key) is string text ? new Ulid(text) : throw new FormatException($"The input field '{key}' is not a ULID.");
    }

    public bool? Boolean(string key, bool? fallback = false, bool strict = false)
    {
        if (strict && EmptyInput(key)) return fallback;
        var value = Input(key, fallback);
        return FilterText(value)?.ToLowerInvariant() switch
        {
            "1" or "true" or "on" or "yes" => true,
            "" or "0" or "false" or "off" or "no" => false,
            _ => strict ? fallback : false
        };
    }

    public long? Integer(string key, long? fallback = 0, bool strict = false)
    {
        var value = Input(key, fallback);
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

    public double? Float(string key, double? fallback = 0, bool strict = false)
    {
        var value = Input(key, fallback);
        if (value is long integer) return integer;
        if (value is double native) return strict && !double.IsFinite(native) ? fallback : native;
        if (value is not string text) return strict ? fallback : ScalarCount(value);
        if (strict) text = PhpNumber.TrimFilter(text);
        var prefix = PhpNumber.NumericPrefix().Match(text);
        if (!prefix.Success) return strict ? fallback : 0;
        var number = double.Parse(prefix.ValueSpan, CultureInfo.InvariantCulture);
        // PHP's float filter rejects a zero result when the input contains a nonzero digit, even in its exponent.
        if (strict && (prefix.Length != text.Length || !IsFilterStart(text[0]) || !double.IsFinite(number) ||
            (number == 0 && text.AsSpan().IndexOfAnyInRange('1', '9') >= 0))) return fallback;
        return number;
    }

    private static bool IsFilterStart(char first) => char.IsAsciiDigit(first) || first is '+' or '-' or '.';

    public double Clamp(string key, double min, double max, double fallback = 0)
    {
        var number = Input(key) switch
        {
            long integer => integer,
            double native => native,
            string text when TryNumericInput(text, out var parsed) => parsed,
            _ => fallback
        };
        return Number.Clamp(number, min, max);
    }

    private static bool TryNumericInput(string text, out double number)
    {
        text = text.Trim(' ', '\t', '\r', '\n', '\v', '\f');
        var prefix = PhpNumber.NumericPrefix().Match(text);
        number = 0;
        return prefix.Success && prefix.Length == text.Length &&
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }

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
