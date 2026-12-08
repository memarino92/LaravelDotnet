using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed record DecimalPlaces(int Minimum, int Maximum, string Display)
    {
        public static DecimalPlaces Parse(string arguments)
        {
            var parts = arguments.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length > 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var minimum)
                || !int.TryParse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var maximum))
                throw new ArgumentException($"Invalid bounds for validation rule [decimal:{arguments}].");
            return new(minimum, maximum, string.Join('-', parts));
        }

        public string? ErrorFor(JsonElement value)
        {
            var text = TextOrNumber(value);
            if (text is not null)
            {
                var match = DecimalNotation().Match(text);
                var count = match.Groups["fraction"].Length;
                if (match.Success && count >= Minimum && count <= Maximum)
                    return null;
            }
            return $"must have {Display} decimal places.";
        }
    }

    [GeneratedRegex(@"^[+-]?[0-9]+(?:\.(?<fraction>[0-9]*))?$|^[+-]?\.(?<fraction>[0-9]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex DecimalNotation();

    private static string? TextOrNumber(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer.ToString(CultureInfo.InvariantCulture),
        JsonValueKind.Number => SizeLimit.FloatText(value.GetDouble()),
        _ => null
    };

    private static bool IsNumeric(JsonElement value, bool strict)
        => value.ValueKind == JsonValueKind.Number ||
            (!strict && value.ValueKind == JsonValueKind.String && NumericString().IsMatch(value.GetString()!));

    private static bool IsInteger(JsonElement value, bool strict)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _))
            return true;
        if (strict)
            return false;

        // FILTER_VALIDATE_INT first casts scalar inputs to PHP strings. The stock float precision is 14.
        var text = value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDouble().ToString("G14", CultureInfo.InvariantCulture),
            JsonValueKind.String => PhpNumber.TrimFilter(value.GetString()!),
            JsonValueKind.True => "1",
            _ => null
        };
        return text is not null && PhpNumber.IsFilterInteger(text);
    }

    [GeneratedRegex(@"\A[ \t\r\n]*[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?[ \t\r\n]*\z",
        RegexOptions.NonBacktracking)]
    private static partial Regex NumericString();
}
