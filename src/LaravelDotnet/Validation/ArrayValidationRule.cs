using System.Globalization;

namespace LaravelDotnet.Validation;

/// <summary>Composes an array key allowlist and item-count constraints.</summary>
public sealed class ArrayValidationRule(params object?[] keys) : INativeRuleBundle
{
    private readonly object?[] keys = NativeRuleDeclaration.Capture(keys);
    private readonly List<string> constraints = [];
    private ArrayValidationRule Add(string rule) { constraints.Add(rule); return this; }
    public ArrayValidationRule Between(int min, int max) => Add("between:" + Text(min) + "," + Text(max));
    public ArrayValidationRule Exactly(int value) => Add("size:" + Text(value));
    public ArrayValidationRule Max(int value) => Add("max:" + Text(value));
    public ArrayValidationRule Min(int value) => Add("min:" + Text(value));
    public override string ToString() => string.Join('|', new[] { keys.Length == 0 ? "array" : "array:" + string.Join(',', keys.Select(NativeRuleDeclaration.ParameterText)) }.Concat(constraints).Distinct(StringComparer.Ordinal));
    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
}
