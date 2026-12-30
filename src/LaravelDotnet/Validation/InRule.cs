using System.Collections;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Creates a quoted Laravel in rule from scalar values, enums or a collection.</summary>
public sealed class InRule(params object?[] values)
{
    private readonly string declaration = MembershipRuleDeclaration.Format("in", values);
    public override string ToString() => declaration;
}

internal static class MembershipRuleDeclaration
{
    internal static string Format(string name, object?[] values)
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
        return name + ":" + string.Join(',', items.Select(value =>
            "\"" + Str.StringValue(value is Enum choice ? EnumNames.BackingValue(choice) : value).Replace("\"", "\"\"") + "\""));
    }
}
