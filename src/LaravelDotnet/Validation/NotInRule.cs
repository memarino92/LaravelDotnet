namespace LaravelDotnet.Validation;

/// <summary>Creates a quoted Laravel not_in rule from scalar values, enums or a collection.</summary>
public sealed class NotInRule(params object?[] values)
{
    private readonly string declaration = MembershipRuleDeclaration.Format("not_in", values);
    public override string ToString() => declaration;
}
