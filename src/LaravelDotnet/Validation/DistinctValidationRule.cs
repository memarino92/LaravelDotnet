namespace LaravelDotnet.Validation;

/// <summary>Requires distinct values with ordered, deduplicated comparison options.</summary>
public sealed class DistinctValidationRule : ParameterizedValidationRule
{
    private readonly List<string> options = [];
    public DistinctValidationRule Strict() { options.Add("strict"); return this; }
    public DistinctValidationRule IgnoreCase() { options.Add("ignore_case"); return this; }
    public override IReadOnlyList<object?> ToArray() => ["distinct", .. options.Distinct(StringComparer.Ordinal)];
}
