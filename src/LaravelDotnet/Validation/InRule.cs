using System.Collections;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Creates a quoted Laravel in rule from scalar values, enums or a collection.</summary>
public sealed class InRule(params object?[] values) : INativeStringRule
{
    private readonly object?[] choices = MembershipRuleDeclaration.Capture(values);
    public override string ToString() => MembershipRuleDeclaration.Format("in", choices);
}

internal static class MembershipRuleDeclaration
{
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

    internal static string Format(string name, IReadOnlyList<object?> values) => name + ":" + string.Join(',', values.Select(value =>
        "\"" + ParameterText(value).Replace("\"", "\"\"") + "\""));

    private static string ParameterText(object? value)
    {
        if (value is Enum choice) value = EnumNames.BackingValue(choice);
        if (value is System.Text.Json.JsonElement json) value = JsonData.ConvertJson(json);
        if (value is null or bool) return Str.StringValue(value);
        if (Arr.Accessible(value)) return "Array";
        if (value is double number) return PhpNumber.FloatText(number);
        if (value is float single) return PhpNumber.FloatText(single);
        if (value is decimal precise) return PhpNumber.FloatText((double)precise);
        if (value is DateTime or DateTimeOffset or DateOnly) throw new InvalidOperationException("Membership rule parameters cannot convert a date object to a string.");
        return DataString.Read(value, strict: true) ?? throw new InvalidOperationException("Membership rule parameters require string-convertible values.");
    }
}
