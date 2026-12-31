namespace LaravelDotnet.Validation;

/// <summary>Creates a quoted Laravel not_in rule from scalar values, enums or a collection.</summary>
public sealed class NotInRule(params object?[] values) : INativeStringRule
{
    private readonly object?[] choices = MembershipRuleDeclaration.Capture(values);
    public override string ToString() => MembershipRuleDeclaration.Format("not_in", choices);
}
