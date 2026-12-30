using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

internal static class ImageDimensionsConstraint
{
    internal static Dictionary<string, string?> Named(IEnumerable<string?> parameters)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var parameter in parameters)
        {
            var parts = (parameter ?? "").Split('=', 2);
            result[parts[0]] = parts.Length == 2 ? parts[1] : null;
        }
        return result;
    }
    internal static bool Check(ImageDimensions dimensions, string[] parameters)
    {
        if (parameters.Length == 0) throw new ArgumentException("Validation rule dimensions requires at least 1 parameters.");
        var named = Named(parameters);
        var width = dimensions.Width; var height = dimensions.Height;
        foreach (var (name, actual, comparison) in new[]
        {
            ("width", width, 0), ("height", height, 0), ("min_width", width, -1),
            ("min_height", height, -1), ("max_width", width, 1), ("max_height", height, 1)
        })
        {
            if (!named.TryGetValue(name, out var expected) || expected is null) continue;
            var order = Arr.CompareValues(actual, expected);
            if (comparison == 0 ? order != 0 : comparison < 0 ? order < 0 : order > 0) return false;
        }
        if (height == 0 && new[] { "ratio", "min_ratio", "max_ratio" }.Any(name => named.TryGetValue(name, out var text) && text is not null))
            throw new DivideByZeroException("Cannot evaluate an image aspect ratio with zero height.");
        var precision = 1 / (Math.Max((width + (double)height) / 2, height) + 1);
        var ratio = width / (double)height;
        foreach (var name in new[] { "ratio", "min_ratio", "max_ratio" })
        {
            if (!named.TryGetValue(name, out var expected) || expected is null) continue;
            var target = Ratio(expected);
            var difference = name == "max_ratio" ? ratio - target : target - ratio;
            if ((name == "ratio" ? Math.Abs(difference) : difference) > precision) return false;
        }
        return true;
    }
    private static double Ratio(string value)
    {
        if (value.Length == 0) throw new ArgumentException("An image dimension ratio must not be empty.");
        // sscanf('%f/%d') keeps partial numeric matches; array_filter replaces zero components with one.
        var match = PhpNumber.NumericPrefix().Match(value);
        var numerator = match.Success && double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && parsed != 0 ? parsed : 1;
        var denominator = 1d;
        if (match.Success && match.Length < value.Length && value[match.Length] == '/')
        {
            var rest = value[(match.Length + 1)..].TrimStart(' ', '\t', '\r', '\n', '\v', '\f');
            var length = rest.Length > 0 && rest[0] is '+' or '-' ? 1 : 0;
            while (length < rest.Length && char.IsAsciiDigit(rest[length])) length++;
            if (double.TryParse(rest[..length], NumberStyles.Integer, CultureInfo.InvariantCulture, out var divisor) && divisor != 0) denominator = divisor;
        }
        return numerator / denominator;
    }
}
