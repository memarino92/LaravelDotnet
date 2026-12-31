using System.Collections;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

internal static class NativeRuleDeclaration
{
    internal static object? ConditionalParameter(object? value, bool jsonNumbers = false)
    {
        if (value is System.Text.Json.JsonElement json) value = JsonData.ConvertJson(json);
        if (value is string) return value;
        if (!jsonNumbers) return value is null ? "null" : value is bool flag ? (flag ? "true" : "false") : ParameterText(value);
        if (value is double number && !double.IsFinite(number) || value is float single && !float.IsFinite(single)) return false;
        var encoded = System.Text.Json.JsonSerializer.Serialize(value);
        if (value is double or float or decimal && encoded.IndexOfAny(['E', 'e']) is var exponentAt && exponentAt >= 0)
        {
            var mantissa = encoded[..exponentAt];
            var exponent = int.Parse(encoded.AsSpan(exponentAt + 1), System.Globalization.CultureInfo.InvariantCulture);
            return (mantissa.Contains('.') ? mantissa : mantissa + ".0") + "e" + exponent.ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture);
        }
        return encoded;
    }

    internal static object?[] Capture(object?[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        IEnumerable<object?> items = values;
        if (values.Length == 1)
        {
            var source = values[0];
            if (source is IArrayable arrayable) source = arrayable.ToArrayValue();
            if (source is not null && Arr.Accessible(source)) items = Arr.Entries(source).Select(pair => pair.Value);
            else if (source is IEnumerable sequence and not string) items = sequence.Cast<object?>();
        }
        return items.Select(Arr.Copy).ToArray();
    }

    internal static string Quoted(string name, IReadOnlyList<object?> values) => name + ":" + string.Join(',', values.Select(value =>
        "\"" + ParameterText(value).Replace("\"", "\"\"") + "\""));

    internal static string ParameterText(object? value)
    {
        if (value is Enum choice) value = EnumNames.BackingValue(choice);
        if (value is System.Text.Json.JsonElement json) value = JsonData.ConvertJson(json);
        if (value is null or bool) return Str.StringValue(value);
        if (Arr.Accessible(value)) return "Array";
        if (value is double number) return PhpNumber.FloatText(number);
        if (value is float single) return PhpNumber.FloatText(single);
        if (value is decimal precise) return PhpNumber.FloatText((double)precise);
        if (value is DateTime or DateTimeOffset or DateOnly) throw new InvalidOperationException("Rule parameters cannot convert a date object to a string.");
        return DataString.Read(value, strict: true) ?? throw new InvalidOperationException("Rule parameters require string-convertible values.");
    }
}
