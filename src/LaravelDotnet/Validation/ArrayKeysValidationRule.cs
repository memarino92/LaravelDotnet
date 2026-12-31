namespace LaravelDotnet.Validation;

/// <summary>Restricts array keys using Laravel's comma-joined array_keys declaration.</summary>
public sealed class ArrayKeysValidationRule(params object?[] keys) : INativeStringRule
{
    private readonly object?[] keys = NativeRuleDeclaration.Capture(keys);
    public override string ToString() => "array_keys:" + string.Join(',', keys.Select(NativeRuleDeclaration.ParameterText));
}
