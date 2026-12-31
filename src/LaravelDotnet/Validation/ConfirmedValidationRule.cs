namespace LaravelDotnet.Validation;

/// <summary>Requires matching confirmation, optionally using an explicit field name.</summary>
public sealed class ConfirmedValidationRule : ParameterizedValidationRule
{
    private string? confirmationField;
    public ConfirmedValidationRule CustomField(string field)
    { ArgumentNullException.ThrowIfNull(field); confirmationField = field; return this; }
    public override IReadOnlyList<object?> ToArray() => confirmationField is null ? ["confirmed"] : ["confirmed", confirmationField];
}
