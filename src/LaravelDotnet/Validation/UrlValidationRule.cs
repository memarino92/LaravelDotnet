namespace LaravelDotnet.Validation;

/// <summary>Validates URLs with an optional list of permitted protocols.</summary>
public sealed class UrlValidationRule : ParameterizedValidationRule
{
    private string[] protocols = [];
    public UrlValidationRule Protocols(params string[] protocols)
    { ArgumentNullException.ThrowIfNull(protocols); this.protocols = [.. protocols]; return this; }
    public override IReadOnlyList<object?> ToArray() => ["url", .. protocols];
}
