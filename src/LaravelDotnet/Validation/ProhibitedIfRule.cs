namespace LaravelDotnet.Validation;

/// <summary>Emits prohibited when the supplied condition holds, otherwise an empty declaration.</summary>
public sealed class ProhibitedIfRule
{
    private readonly Func<bool> condition;
    public ProhibitedIfRule(bool condition) => this.condition = () => condition;
    public ProhibitedIfRule(Func<bool> condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        this.condition = condition;
    }
    public override string ToString() => condition() ? "prohibited" : "";
}
