using System.Collections.ObjectModel;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Produces rules for a concrete field before validation begins.</summary>
public sealed class ForEachValidationRule
{
    private readonly Func<ForEachValidationContext, object?> callback;
    public ForEachValidationRule(Func<ForEachValidationContext, object?> callback)
    { ArgumentNullException.ThrowIfNull(callback); this.callback = callback; }
    internal object? Invoke(object? value, string attribute, IReadOnlyDictionary<string, object?> data, object? context) =>
        callback(new(Arr.Copy(value), attribute, new ReadOnlyDictionary<string, object?>(data.ToDictionary(pair => pair.Key, pair => Arr.Copy(pair.Value), StringComparer.Ordinal)), Arr.Copy(context)));
}

/// <summary>The original value, concrete attribute, gathered data and containing item supplied during rule compilation.</summary>
public sealed record ForEachValidationContext(object? Value, string Attribute, IReadOnlyDictionary<string, object?> Data, object? Context);

/// <summary>Selects a rule set using the data available to the rule compiler.</summary>
public sealed class ConditionalValidationRules
{
    private readonly Func<IReadOnlyDictionary<string, object?>, bool> condition;
    private readonly object? rules, otherwise;
    public ConditionalValidationRules(bool condition, object? rules, object? otherwise = null) : this(_ => condition, rules, otherwise) { }
    public ConditionalValidationRules(Func<IReadOnlyDictionary<string, object?>, bool> condition, object? rules, object? otherwise = null)
    { ArgumentNullException.ThrowIfNull(condition); this.condition = condition; this.rules = NativeRuleCompilation.Capture(rules); this.otherwise = NativeRuleCompilation.Capture(otherwise); }
    internal object? Select(IReadOnlyDictionary<string, object?> data) => condition(new ReadOnlyDictionary<string, object?>(data.ToDictionary(pair => pair.Key, pair => Arr.Copy(pair.Value), StringComparer.Ordinal))) ? rules : otherwise;
}
