namespace LaravelDotnet.Validation;

/// <summary>Validates any IP address, or a selected IP version.</summary>
public sealed class IpAddressValidationRule : INativeStringRule
{
    private int? version;
    public IpAddressValidationRule Version(int version)
    {
        if (version is not (4 or 6))
            throw new ArgumentException($"The provided IP version {version} is invalid. Please use one of these: 4, 6");
        this.version = version;
        return this;
    }
    public override string ToString() => version is null ? "ip" : "ipv" + version.Value;
}
