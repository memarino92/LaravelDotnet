namespace LaravelDotnet.Validation;

/// <summary>Emits required when the supplied condition holds, otherwise an empty declaration.</summary>
public sealed class RequiredIfRule
{
    private readonly Func<bool> condition;
    public RequiredIfRule(bool? condition) => this.condition = () => condition == true;
    public RequiredIfRule(Func<bool> condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        this.condition = condition;
    }
    public override string ToString() => condition() ? "required" : "";
}
