using System.Globalization;
using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    // Compare decimal strings without rounding them or expanding their exponents into zeroes.
    private sealed record DecimalSize(int Sign, long Order, string Digits) : IComparable<DecimalSize>
    {
        public static DecimalSize? Parse(string text)
        {
            if (!NumericString().IsMatch(text))
                return null;
            text = text.Trim();
            var exponent = 0;
            var exponentAt = text.IndexOfAny(['e', 'E']);
            if (exponentAt >= 0)
            {
                if (!int.TryParse(text.AsSpan(exponentAt + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                        out exponent) || exponent is < -1000 or > 1000)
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

        public string? ErrorFor(Field field, JsonElement value)
        {
            var size = Name is "digits" or "min_digits" or "max_digits" or "digits_between"
                ? CountDigits(value) : Measure(field.Numeric, value);
            if (size is not null && (Name is "max" or "max_digits" || size.CompareTo(Lower) >= 0)
                && (Name is "min" or "min_digits" || size.CompareTo(Upper) <= 0))
                return null;

            var unit = field.Numeric ? "" : field.Array ? " items" : " characters";
            return Name switch
            {
                "digits" => $"must be {LowerText} digits.",
                "min_digits" => $"must have at least {LowerText} digits.",
                "max_digits" => $"must not have more than {UpperText} digits.",
                "digits_between" => $"must be between {LowerText} and {UpperText} digits.",
                "min" when field.Array && !field.Numeric => $"must have at least {LowerText} items.",
                "max" when field.Array && !field.Numeric => $"must not have more than {UpperText} items.",
                "size" when field.Array && !field.Numeric => $"must contain {LowerText} items.",
                "between" when field.Array && !field.Numeric => $"must have between {LowerText} and {UpperText} items.",
                "min" => $"must be at least {LowerText}{unit}.",
                "max" => $"must not be greater than {UpperText}{unit}.",
                "between" => $"must be between {LowerText} and {UpperText}{unit}.",
                _ => $"must be {LowerText}{unit}."
            };
        }

        private static DecimalSize? Measure(bool numeric, JsonElement value)
        {
            var text = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString()!,
                JsonValueKind.Number when value.TryGetInt64(out var integer) => integer.ToString(CultureInfo.InvariantCulture),
                JsonValueKind.Number => FloatText(value.GetDouble()),
                JsonValueKind.True => "1",
                _ => ""
            };
            if (numeric && IsNumeric(value, strict: false))
                return DecimalSize.Parse(text);
            var length = value.ValueKind switch
            {
                JsonValueKind.Array => value.GetArrayLength(),
                JsonValueKind.Object => value.EnumerateObject().Count(),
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

        public static string FloatText(double value)
        {
            var text = value.ToString("G14", CultureInfo.InvariantCulture);
            var e = text.IndexOf('E');
            if (e < 0)
                return text;
            var mantissa = text[..e];
            var exponent = int.Parse(text.AsSpan(e + 1), CultureInfo.InvariantCulture);
            return (mantissa.Contains('.') ? mantissa : mantissa + ".0") + "E" +
                exponent.ToString("+0;-0;0", CultureInfo.InvariantCulture);
        }
    }
}
