using System.Globalization;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Support;

internal static partial class PhpNumber
{
    internal static double ClampValue(object? value, double min, double max, double fallback)
    {
        var number = value switch
        {
            byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal =>
                Convert.ToDouble(value, CultureInfo.InvariantCulture),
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

    internal static string FloatText(double value)
    {
        var text = value.ToString("G14", CultureInfo.InvariantCulture);
        var e = text.IndexOf('E');
        if (e < 0) return text;
        var mantissa = text[..e];
        var exponent = int.Parse(text.AsSpan(e + 1), CultureInfo.InvariantCulture);
        return (mantissa.Contains('.') ? mantissa : mantissa + ".0") + "E" +
            exponent.ToString("+0;-0;0", CultureInfo.InvariantCulture);
    }

    internal static string TrimFilter(string text) => text.Trim(' ', '\t', '\r', '\n', '\v');

    internal static bool IsFilterInteger(string text) => IntegerString().IsMatch(text) &&
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);

    internal static bool TryFilterFloat(string source, out double number)
    {
        var text = TrimFilter(source);
        number = 0;
        if (text.Length == 0 || !(char.IsAsciiDigit(text[0]) || text[0] is '+' or '-' or '.')) return false;
        // PHP rejects a zero result if even the exponent contains a nonzero digit.
        return NumericPrefix().Match(text).Length == text.Length &&
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number) &&
            (number != 0 || text.AsSpan().IndexOfAnyInRange('1', '9') < 0);
    }

    [GeneratedRegex(@"\A[+-]?(?:0|[1-9][0-9]*)\z", RegexOptions.NonBacktracking)]
    private static partial Regex IntegerString();

    [GeneratedRegex(@"\A[ \t\r\n\f\v]*[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?", RegexOptions.NonBacktracking)]
    internal static partial Regex NumericPrefix();
}
