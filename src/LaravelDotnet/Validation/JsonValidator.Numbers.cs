using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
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
            JsonValueKind.String => value.GetString()!.Trim(' ', '\t', '\r', '\n', '\v'),
            JsonValueKind.True => "1",
            _ => null
        };
        return text is not null && IntegerString().IsMatch(text) &&
            long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);
    }

    [GeneratedRegex(@"\A[+-]?(?:0|[1-9][0-9]*)\z", RegexOptions.NonBacktracking)]
    private static partial Regex IntegerString();

    [GeneratedRegex(@"\A[ \t\r\n]*[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?[ \t\r\n]*\z",
        RegexOptions.NonBacktracking)]
    private static partial Regex NumericString();
}
