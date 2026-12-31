namespace LaravelDotnet.Validation;

/// <summary>Validates UUIDs, optionally restricting their version or the nil/max values.</summary>
public sealed class UuidValidationRule : ParameterizedValidationRule
{
    private object? version;
    public UuidValidationRule Version(long version) { this.version = version; return this; }
    public UuidValidationRule Version(string version)
    { ArgumentNullException.ThrowIfNull(version); this.version = version; return this; }
    public override IReadOnlyList<object?> ToArray() => version is null ? ["uuid"] : ["uuid", version];
}
