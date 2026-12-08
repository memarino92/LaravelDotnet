using System.Globalization;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Support;

internal static partial class PhpNumber
{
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

    [GeneratedRegex(@"\A[+-]?(?:0|[1-9][0-9]*)\z", RegexOptions.NonBacktracking)]
    private static partial Regex IntegerString();

    [GeneratedRegex(@"\A[ \t\r\n\f\v]*[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?", RegexOptions.NonBacktracking)]
    internal static partial Regex NumericPrefix();
}
