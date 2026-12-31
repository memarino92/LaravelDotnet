namespace LaravelDotnet.Validation;

/// <summary>Creates a quoted Laravel in rule from scalar values, enums or a collection.</summary>
public sealed class InRule(params object?[] values) : INativeStringRule
{
    private readonly object?[] choices = NativeRuleDeclaration.Capture(values);
    public override string ToString() => NativeRuleDeclaration.Quoted("in", choices);
}
