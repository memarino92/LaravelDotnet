namespace LaravelDotnet.Validation;

/// <summary>Emits exclude when the supplied condition holds, otherwise an empty declaration.</summary>
public sealed class ExcludeIfRule
{
    private readonly Func<bool> condition;
    public ExcludeIfRule(bool condition) => this.condition = () => condition;
    public ExcludeIfRule(Func<bool> condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        this.condition = condition;
    }
    public override string ToString() => condition() ? "exclude" : "";
}
