using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal static bool NativeNumeric(object? value, bool strict = false) => value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal
        || !strict && value is string text && NumericString().IsMatch(text);
    internal static string NativeNumberText(object? value) => value switch
    {
        float or double or decimal => PhpNumber.FloatText(Convert.ToDouble(value, CultureInfo.InvariantCulture)),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
    };
    internal static string? NativeDigitsError(string name, object? value, string[] parameters)
    {
        var required = name == "digits_between" ? 2 : 1;
        if (parameters.Length < required) throw new ArgumentException($"Validation rule {name} requires at least {required} parameters.");
        var text = value is string || NativeNumeric(value) ? NativeNumberText(value) : null;
        var valid = text is not null && text.All(char.IsAsciiDigit) && (name switch
        {
            "digits" => Arr.ValuesEqual(text.Length, parameters[0], strict: false),
            "min_digits" => Arr.CompareValues(text.Length, parameters[0]) >= 0,
            "max_digits" => Arr.CompareValues(text.Length, parameters[0]) <= 0,
            _ => Arr.CompareValues(text.Length, parameters[0]) >= 0 && Arr.CompareValues(text.Length, parameters[1]) <= 0
        });
        if (valid) return null;
        return name switch
        {
            "digits" => "The :attribute field must be :digits digits.",
            "min_digits" => "The :attribute field must have at least :min digits.",
            "max_digits" => "The :attribute field must not have more than :max digits.",
            _ => "The :attribute field must be between :min and :max digits."
        };
    }
    internal static string? NativeScalarError(string name, object? value, string[] parameters)
    {
        var strict = parameters.FirstOrDefault() == "strict";
        if (name == "string") return value is string ? null : "The :attribute field must be a string.";
        if (name == "integer") return (strict ? Arr.Integral(value) : value is true || DataNumber.Integer(value, null, strict: true) is not null)
            ? null : "The :attribute field must be an integer.";
        if (name == "numeric") return NativeNumeric(value, strict) ? null : "The :attribute field must be a number.";
        if (parameters.Length == 0) throw new ArgumentException("Validation rule decimal requires at least 1 parameters.");
        var match = NativeNumeric(value) ? DecimalNotation().Match(NativeNumberText(value)) : null;
        var count = match?.Groups["fraction"].Length ?? 0;
        return match is { Success: true } && double.TryParse(parameters[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var minimum)
            && (parameters.Length == 1 ? count == minimum : double.TryParse(parameters[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var maximum) && count >= minimum && count <= maximum)
            ? null : "The :attribute field must have :decimal decimal places.";
    }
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
        JsonValueKind.Number => PhpNumber.FloatText(value.GetDouble()),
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
