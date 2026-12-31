namespace LaravelDotnet.Validation;

/// <summary>Requires an array not to contain any supplied scalar or enum choice.</summary>
public sealed class DoesntContainValidationRule(params object?[]? values) : INativeStringRule
{
    private readonly object?[] values = NativeRuleDeclaration.Capture(values ?? [null]);
    public override string ToString() => NativeRuleDeclaration.Quoted("doesnt_contain", values);
}
