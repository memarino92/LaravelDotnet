using System.Globalization;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal static void ValidateNativeSizeBounds(string name, string[] parameters) => SizeLimit.Parse(name, string.Join(',', parameters));
    internal static bool NativeSizePasses(string name, string[] parameters, object? native, bool numeric)
    {
        var bounds = SizeLimit.Parse(name, string.Join(',', parameters));
        var size = NativeMeasuredSize(native, numeric);
        return size is not null && (name == "max" || size.CompareTo(bounds.Lower) >= 0) && (name == "min" || size.CompareTo(bounds.Upper) <= 0);
    }
    private static DecimalSize? NativeMeasuredSize(object? native, bool numeric) => DecimalSize.Parse(NativeMeasureText(native, numeric));
    internal static string NativeMeasureText(object? native, bool numeric) => native switch
    {
        Microsoft.AspNetCore.Http.IFormFile file => (file.Length / 1024m).ToString(CultureInfo.InvariantCulture),
        _ when numeric && NativeNumeric(native) => NativeNumberText(native),
        _ when Arr.Accessible(native) => Arr.Entries(native!).Count().ToString(CultureInfo.InvariantCulture),
        _ => NativeSizeString(native).EnumerateRunes().Count().ToString(CultureInfo.InvariantCulture)
    };
    private static string NativeSizeString(object? value) => value switch
    {
        false or null => "", true => "1",
        _ when NativeNumeric(value) => NativeNumberText(value),
        DateTime or DateTimeOffset or DateOnly or Enum => throw new InvalidOperationException("Size validation cannot convert a date or enum object to a string."),
        _ => DataString.Read(value, strict: true) ?? throw new InvalidOperationException("Size validation requires a string-convertible value.")
    };
    internal static bool NativeComparisonPasses(string name, string[] parameters, object? value, JsonFieldValidationContext context, bool numeric)
    {
        if (parameters.Length == 0) throw new ArgumentException($"Validation rule {name} requires at least 1 parameters.");
        var other = FilePolicy.NativePlain(context.GetNativeValue(parameters[0]));
        var valueNumeric = NativeNumeric(value);
        var literal = other is null && valueNumeric && NativeNumeric(parameters[0]);
        if (!literal && NativeNumeric(parameters[0])) return false;
        if (!literal && !(numeric && valueNumeric && NativeNumeric(other)) && NativeType(value) != NativeType(other)) return false;
        var first = NativeMeasuredSize(value, numeric);
        var second = literal ? DecimalSize.Parse(parameters[0], constrainExponent: false) : NativeMeasuredSize(other, numeric);
        if (first is null || second is null) return false;
        var comparison = first.CompareTo(second);
        return name switch { "gt" => comparison > 0, "gte" => comparison >= 0, "lt" => comparison < 0, _ => comparison <= 0 };
    }
    private static string NativeType(object? value) => value switch
    {
        null => "null", bool => "bool", string => "string", Microsoft.AspNetCore.Http.IFormFile => "object",
        _ when Arr.Integral(value) => "int", float or double or decimal => "float", _ when Arr.Accessible(value) => "array", _ => "object"
    };
    // Compare decimal strings without rounding them or expanding their exponents into zeroes.
    private sealed record DecimalSize(int Sign, long Order, string Digits) : IComparable<DecimalSize>
    {
        public static DecimalSize? Parse(string text, bool constrainExponent = true)
        {
            if (!NumericString().IsMatch(text))
                return null;
            text = text.Trim();
            var exponent = 0;
            var exponentAt = text.IndexOfAny(['e', 'E']);
            if (exponentAt >= 0)
            {
                if (!int.TryParse(text.AsSpan(exponentAt + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                        out exponent) || (constrainExponent && exponent is < -1000 or > 1000))
                    return null;
                text = text[..exponentAt];
            }
            var sign = text.StartsWith('-') ? -1 : 1;
            var point = text.IndexOf('.');
            var fractionLength = point < 0 ? 0 : text.Length - point - 1;
            var digits = text.TrimStart('+', '-').Replace(".", "").TrimStart('0');
            return digits.Length == 0 ? new(0, 0, "") :
                new(sign, (long)digits.Length - fractionLength + exponent, digits.TrimEnd('0'));
        }

        public int CompareTo(DecimalSize? other)
        {
            if (other is null) return 1;
            if (Sign != other.Sign) return Sign.CompareTo(other.Sign);
            var byOrder = Order.CompareTo(other.Order);
            return Sign * (byOrder != 0 ? byOrder : Math.Sign(string.CompareOrdinal(Digits, other.Digits)));
        }
    }

    private sealed record SizeLimit(string Name, string LowerText, string UpperText, DecimalSize Lower, DecimalSize Upper)
    {
        public static SizeLimit Parse(string name, string argument)
        {
            var parts = argument.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length != (name is "between" or "digits_between" ? 2 : 1) ||
                DecimalSize.Parse(parts[0]) is not { } lower || DecimalSize.Parse(parts[^1]) is not { } upper)
                throw new ArgumentException($"Invalid bounds for validation rule [{name}:{argument}].");
            return new(name, parts[0], parts[^1], lower, upper);
        }

        public string? ErrorFor(Field field, JsonElement value, bool numeric)
        {
            var size = Name is "digits" or "min_digits" or "max_digits" or "digits_between"
                ? CountDigits(value) : Measure(numeric, value);
            if (size is not null && (Name is "max" or "max_digits" || size.CompareTo(Lower) >= 0)
                && (Name is "min" or "min_digits" || size.CompareTo(Upper) <= 0))
                return null;

            var unit = numeric ? "" : field.Array ? " items" : " characters";
            return Name switch
            {
                "digits" => $"must be {LowerText} digits.",
                "min_digits" => $"must have at least {LowerText} digits.",
                "max_digits" => $"must not have more than {UpperText} digits.",
                "digits_between" => $"must be between {LowerText} and {UpperText} digits.",
                "min" when field.Array && !numeric => $"must have at least {LowerText} items.",
                "max" when field.Array && !numeric => $"must not have more than {UpperText} items.",
                "size" when field.Array && !numeric => $"must contain {LowerText} items.",
                "between" when field.Array && !numeric => $"must have between {LowerText} and {UpperText} items.",
                "min" => $"must be at least {LowerText}{unit}.",
                "max" => $"must not be greater than {UpperText}{unit}.",
                "between" => $"must be between {LowerText} and {UpperText}{unit}.",
                _ => $"must be {LowerText}{unit}."
            };
        }

        public static DecimalSize? Measure(bool numeric, JsonElement value)
        {
            var text = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString()!,
                JsonValueKind.Number when value.TryGetInt64(out var integer) => integer.ToString(CultureInfo.InvariantCulture),
                JsonValueKind.Number => PhpNumber.FloatText(value.GetDouble()),
                JsonValueKind.True => "1",
                _ => ""
            };
            if (numeric && IsNumeric(value, strict: false))
                return DecimalSize.Parse(text);
            var length = value.ValueKind switch
            {
                JsonValueKind.Array => value.GetArrayLength(),
                JsonValueKind.Object => Entries(value).Count(),
                _ => text.EnumerateRunes().Count()
            };
            return DecimalSize.Parse(length.ToString(CultureInfo.InvariantCulture));
        }

        private static DecimalSize? CountDigits(JsonElement value)
        {
            var text = TextOrNumber(value);
            return text is not null && text.All(char.IsAsciiDigit)
                ? DecimalSize.Parse(text.Length.ToString(CultureInfo.InvariantCulture)) : null;
        }

    }
}
