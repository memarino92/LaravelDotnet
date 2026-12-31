namespace LaravelDotnet.Validation;

/// <summary>Requires an array to contain the supplied scalar or enum choices.</summary>
public sealed class ContainsValidationRule(params object?[]? values) : INativeStringRule
{
    private readonly object?[] values = NativeRuleDeclaration.Capture(values ?? [null]);
    public override string ToString() => NativeRuleDeclaration.Quoted("contains", values);
}
