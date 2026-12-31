using LaravelDotnet.Auth;
using LaravelDotnet.Database.Eloquent;

namespace LaravelDotnet.Validation;

public static partial class Rule
{
    public static CanValidationRule Can(Gate gate, string ability, params object?[] arguments) => new(gate, ability, arguments);
    public static CanValidationRule Can(Gate gate, System.Enum ability, params object?[] arguments) => new(gate, Gate.AbilityName(ability), arguments);
    public static ConditionalValidationRules When(bool condition, object? rules, object? otherwise = null) => new(condition, rules, otherwise);
    public static ConditionalValidationRules When(Func<IReadOnlyDictionary<string, object?>, bool> condition, object? rules, object? otherwise = null) => new(condition, rules, otherwise);
    public static ConditionalValidationRules Unless(bool condition, object? rules, object? otherwise = null) => new(!condition, rules, otherwise);
    public static ConditionalValidationRules Unless(Func<IReadOnlyDictionary<string, object?>, bool> condition, object? rules, object? otherwise = null)
    { ArgumentNullException.ThrowIfNull(condition); return new(data => !condition(data), rules, otherwise); }
    public static ArrayValidationRule Array(params object?[]? keys) => new(keys ?? []);
    public static ArrayKeysValidationRule ArrayKeys(params object?[]? keys) => new(keys ?? [null]);
    public static ForEachValidationRule ForEach(Func<ForEachValidationContext, object?> callback) => new(callback);
    public static UniqueRule Unique(string table, string? column = null) => new(table, column);
    public static UniqueRule Unique<T>(string? column = null, string? connectionName = null) where T : Model, new() => UniqueRule.ForModel<T>(column, connectionName);
    public static ExistsRule Exists(string table, string? column = null) => new(table, column);
    public static ExistsRule Exists<T>(string? column = null, string? connectionName = null) where T : Model, new() => ExistsRule.ForModel<T>(column, connectionName);
    public static InRule In(params object?[]? values) => new(values ?? [null]);
    public static NotInRule NotIn(params object?[]? values) => new(values ?? [null]);
    public static RequiredIfRule RequiredIf(bool? condition) => new(condition);
    public static RequiredIfRule RequiredIf(Func<bool> condition) => new(condition);
    public static RequiredUnlessRule RequiredUnless(bool? condition) => new(condition);
    public static RequiredUnlessRule RequiredUnless(Func<bool> condition) => new(condition);
    public static ExcludeIfRule ExcludeIf(bool condition) => new(condition);
    public static ExcludeIfRule ExcludeIf(Func<bool> condition) => new(condition);
    public static ExcludeUnlessRule ExcludeUnless(bool condition) => new(condition);
    public static ExcludeUnlessRule ExcludeUnless(Func<bool> condition) => new(condition);
    public static ProhibitedIfRule ProhibitedIf(bool condition) => new(condition);
    public static ProhibitedIfRule ProhibitedIf(Func<bool> condition) => new(condition);
    public static ProhibitedUnlessRule ProhibitedUnless(bool condition) => new(condition);
    public static ProhibitedUnlessRule ProhibitedUnless(Func<bool> condition) => new(condition);
    public static DateValidationRule Date() => new();
    public static DateValidationRule DateTime() => new();
    public static EmailValidationRule Email() => new();
    public static EnumValidationRule<T> Enum<T>() where T : struct, System.Enum => new();
    public static FileValidationRule File() => new();
    public static FileValidationRule ImageFile(bool allowSvg = false) => new FileValidationRule().Image(allowSvg);
    public static DimensionsValidationRule Dimensions(IReadOnlyDictionary<string, object?>? constraints = null) => new(constraints);
    public static StringValidationRule String() => new();
    public static NumericValidationRule Numeric(bool strict = false) => new(strict);
    public static AnyOfValidationRule AnyOf(params string[] alternatives) => new(alternatives);
    public static AnyOfValidationRule AnyOf(params object?[] alternatives)
    {
        ArgumentNullException.ThrowIfNull(alternatives);
        var rule = new AnyOfValidationRule();
        foreach (var alternative in alternatives)
        {
            if (alternative is string text) rule.Or(text);
            else if (LaravelDotnet.Support.Arr.Accessible(alternative) && !LaravelDotnet.Support.Arr.IsList(alternative!))
                rule.Or(LaravelDotnet.Support.Arr.Entries(alternative!).ToDictionary(pair => pair.Key, pair => AlternativeRules(pair.Value), StringComparer.Ordinal));
            else rule.Or(AlternativeRules(alternative));
        }
        return rule;
    }
    private static object[] AlternativeRules(object? rules) => rules is null ? [] : rules is string text ? text.Split('|').Cast<object>().ToArray()
        : LaravelDotnet.Support.Arr.Accessible(rules) ? LaravelDotnet.Support.Arr.Entries(rules).Select(pair => pair.Value!).ToArray() : [rules];
    public static ContainsValidationRule Contains(params object?[]? values) => new(values);
    public static DoesntContainValidationRule DoesntContain(params object?[]? values) => new(values);
    public static CompiledValidationRules Compile(string attribute, object? rules, IReadOnlyDictionary<string, object?>? data = null)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        return new(NativeRuleCompilation.CompileAttribute(attribute, rules, data ?? new Dictionary<string, object?>()));
    }
}
