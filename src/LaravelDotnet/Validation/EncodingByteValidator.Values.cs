using System.Globalization;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

internal sealed partial class EncodingByteValidator
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    internal bool Check(Stream stream)
    {
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return Check(content.GetBuffer().AsSpan(0, checked((int)content.Length)));
    }

    internal bool CheckValue(object? value)
    {
        if (value is null) return true;
        if (value is JsonElement element)
        {
            return element.ValueKind switch
            {
                JsonValueKind.Array or JsonValueKind.Object => CheckJsonArray(element),
                JsonValueKind.Null or JsonValueKind.Undefined => true,
                JsonValueKind.String => CheckText(element.GetString()!),
                JsonValueKind.True => CheckText("1"), JsonValueKind.False => CheckText(""),
                _ => CheckText(element.TryGetInt64(out var integer) ? integer.ToString(CultureInfo.InvariantCulture) : PhpNumber.FloatText(element.GetDouble()))
            };
        }
        if (Arr.Accessible(value))
        {
            foreach (var entry in Arr.Entries(value))
            {
                if (!Arr.TryNumericKey(entry.Key, out _) && !CheckText(entry.Key)) return false;
                if (!CheckArrayValue(entry.Value)) return false;
            }
            return true;
        }
        if (!value.GetType().IsValueType && value is not string && value.GetType().GetMethod(nameof(ToString), Type.EmptyTypes)?.DeclaringType != typeof(object))
            return CheckText(value.ToString() ?? "");
        return value switch
        {
            string text => CheckText(text),
            bool flag => CheckText(flag ? "1" : ""),
            float or double or decimal => CheckText(PhpNumber.FloatText(Convert.ToDouble(value, CultureInfo.InvariantCulture))),
            byte or sbyte or short or ushort or int or uint or long or ulong => CheckText(Convert.ToString(value, CultureInfo.InvariantCulture)!),
            _ => throw new ArgumentException("Encoding validation expects a file, string, scalar or array value.")
        };
    }
    private bool CheckText(string text)
    {
        try { return Check(StrictUtf8.GetBytes(text)); }
        catch (EncoderFallbackException) { return false; }
    }
    private bool CheckArrayValue(object? value) => value switch
    {
        string text => CheckText(text),
        JsonElement element when element.ValueKind is JsonValueKind.String or JsonValueKind.Array or JsonValueKind.Object => CheckValue(element),
        _ => value is null || !Arr.Accessible(value) || CheckValue(value)
    };
    private bool CheckJsonArray(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array) return element.EnumerateArray().All(value => CheckArrayValue(value));
        foreach (var property in element.EnumerateObject())
            if ((!Arr.TryNumericKey(property.Name, out _) && !CheckText(property.Name)) || !CheckArrayValue(property.Value)) return false;
        return true;
    }
}
