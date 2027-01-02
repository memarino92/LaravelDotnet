using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Support;

namespace LaravelDotnet.Pagination;

internal static class CursorJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new DoubleConverter(), new SingleConverter() },
    };
    public static string Serialize(object value) => PhpJsonEncoding.Escape(Fluent.SerializeValue(value, Options));
    private static string Number(double value)
    {
        if (!double.IsFinite(value)) throw new JsonException("Cursor numbers must be finite.");
        var text = value.ToString("R", CultureInfo.InvariantCulture); var negative = text.StartsWith('-'); if (negative) text = text[1..];
        var exponent = text.IndexOf('E'); var power = exponent < 0 ? 0 : int.Parse(text.AsSpan(exponent + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var mantissa = exponent < 0 ? text : text[..exponent]; var point = mantissa.IndexOf('.'); if (point < 0) point = mantissa.Length;
        var digits = mantissa.Replace(".", "", StringComparison.Ordinal); var position = point + power;
        while (digits.Length > 1 && digits[0] == '0') { digits = digits[1..]; position--; }
        while (digits.Length > 1 && digits[^1] == '0') digits = digits[..^1];
        string number;
        if (value != 0 && (Math.Abs(value) < 0.0001 || Math.Abs(value) >= 1e17))
        {
            power = position - 1;
            number = digits[0] + "." + (digits.Length > 1 ? digits[1..] : "0") + "e" + (power >= 0 ? "+" : "") + power.ToString(CultureInfo.InvariantCulture);
        }
        else number = position <= 0 ? "0." + new string('0', -position) + digits : position >= digits.Length ? digits + new string('0', position - digits.Length) : digits[..position] + "." + digits[position..];
        return (negative ? "-" : "") + number;
    }
    private sealed class DoubleConverter : JsonConverter<double>
    {
        public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetDouble();
        public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options) => writer.WriteRawValue(Number(value));
    }
    private sealed class SingleConverter : JsonConverter<float>
    {
        public override float Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetSingle();
        public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options)
            => writer.WriteRawValue(Number(double.Parse(value.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)));
    }
}
