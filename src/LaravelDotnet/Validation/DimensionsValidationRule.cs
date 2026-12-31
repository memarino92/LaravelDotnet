using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Composes ordered Laravel image-dimension constraints.</summary>
public sealed class DimensionsValidationRule : INativeStringRule
{
    private readonly Dictionary<string, object?> constraints = new(StringComparer.Ordinal);
    public DimensionsValidationRule(IReadOnlyDictionary<string, object?>? constraints = null)
    {
        if (constraints is not null)
            foreach (var pair in constraints) Set(pair.Key, pair.Value);
    }
    private DimensionsValidationRule Set(string name, object? value)
    {
        constraints[name] = Arr.Copy(value);
        return this;
    }
    public DimensionsValidationRule Width(object? value) => Set("width", value);
    public DimensionsValidationRule Height(object? value) => Set("height", value);
    public DimensionsValidationRule MinWidth(object? value) => Set("min_width", value);
    public DimensionsValidationRule MinHeight(object? value) => Set("min_height", value);
    public DimensionsValidationRule MaxWidth(object? value) => Set("max_width", value);
    public DimensionsValidationRule MaxHeight(object? value) => Set("max_height", value);
    public DimensionsValidationRule Ratio(object? value) => Set("ratio", value);
    public DimensionsValidationRule MinRatio(object? value) => Set("min_ratio", value);
    public DimensionsValidationRule MaxRatio(object? value) => Set("max_ratio", value);
    public DimensionsValidationRule RatioBetween(object? min, object? max) => MinRatio(min).MaxRatio(max);
    public DimensionsValidationRule When(bool condition, Action<DimensionsValidationRule> callback, Action<DimensionsValidationRule>? fallback = null)
    { ArgumentNullException.ThrowIfNull(callback); if (condition) callback(this); else fallback?.Invoke(this); return this; }
    public DimensionsValidationRule Unless(bool condition, Action<DimensionsValidationRule> callback, Action<DimensionsValidationRule>? fallback = null) => When(!condition, callback, fallback);
    public override string ToString() => "dimensions:" + string.Join(',', constraints.Select(pair => pair.Key + "=" + ParameterText(pair.Value)));
    private static string ParameterText(object? value) => value switch
    {
        Enum => throw new InvalidOperationException("Dimension parameters cannot convert an enum object to a string."),
        decimal number => Str.StringValue(number),
        _ => NativeRuleDeclaration.ParameterText(value)
    };
}
