using System.Reflection;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Validates declared enum cases, optionally limiting them with Laravel only/except semantics.</summary>
public sealed class EnumValidationRule<T> where T : struct, Enum
{
    private T[] only = [];
    private T[] except = [];

    public EnumValidationRule<T> Only(params T[] values) => Only((IEnumerable<T>)values);
    public EnumValidationRule<T> Only(IEnumerable<T> values)
    {
        only = Cases(values);
        return this;
    }

    public EnumValidationRule<T> Except(params T[] values) => Except((IEnumerable<T>)values);
    public EnumValidationRule<T> Except(IEnumerable<T> values)
    {
        except = Cases(values);
        return this;
    }

    private static T[] Cases(IEnumerable<T> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var cases = values.ToArray();
        if (cases.Any(value => !System.Enum.IsDefined(value)))
            throw new ArgumentException("Enum restrictions must contain declared cases.", nameof(values));
        return cases;
    }

    /// <summary>Accepts an enum instance, its scalar backing value, or a JSON scalar.</summary>
    public bool Passes(object? value)
    {
        if (value is JsonElement element) value = JsonData.ConvertJson(element);
        if (value is T typed) return IsAllowed(typed);
        if (value is Enum) return false;
        return EnumValues<T>.Read(value) is { } parsed && IsAllowed(parsed);
    }

    private bool IsAllowed(T value) => System.Enum.IsDefined(value) &&
        (only.Length > 0 ? only.Contains(value) : !except.Contains(value));

    /// <summary>Creates a JSON validation callback with a snapshot of the current restrictions.</summary>
    public JsonValidationRule ToJsonRule(string message = "The selected :attribute is invalid.")
    {
        ArgumentNullException.ThrowIfNull(message);
        var snapshot = new EnumValidationRule<T>().Only(only).Except(except);
        return new JsonValidationRule(context =>
        {
            if (!snapshot.Passes(context.Value)) context.Fail(message);
        }) { MessageName = "enum" };
    }

    /// <summary>Returns Laravel's quoted in-rule representation of the allowed backing values.</summary>
    public override string ToString()
    {
        var cases = only.Length > 0 ? only : typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static)
            .OrderBy(field => field.MetadataToken).Select(field => (T)field.GetValue(null)!).Where(value => !except.Contains(value));
        return "in:" + string.Join(',', cases.Select(value => "\"" + EnumNames<T>.Key(value).Replace("\"", "\"\"") + "\""));
    }
}
