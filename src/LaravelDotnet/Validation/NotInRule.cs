namespace LaravelDotnet.Validation;

/// <summary>Creates a quoted Laravel not_in rule from scalar values, enums or a collection.</summary>
public sealed class NotInRule(params object?[] values) : INativeStringRule
{
    private readonly object?[] choices = NativeRuleDeclaration.Capture(values);
    public override string ToString() => NativeRuleDeclaration.Quoted("not_in", choices);
}
