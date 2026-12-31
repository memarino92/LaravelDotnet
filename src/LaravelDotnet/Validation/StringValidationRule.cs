namespace LaravelDotnet.Validation;

/// <summary>Composes Laravel string declarations, preserving order and removing identical constraints.</summary>
public sealed class StringValidationRule : INativeRuleBundle
{
    private readonly List<string> constraints = ["string"];
    private StringValidationRule Add(string rule) { constraints.Add(rule); return this; }
    public StringValidationRule Alpha(bool ascii = false) => Add(ascii ? "alpha:ascii" : "alpha");
    public StringValidationRule AlphaDash(bool ascii = false) => Add(ascii ? "alpha_dash:ascii" : "alpha_dash");
    public StringValidationRule AlphaNumeric(bool ascii = false) => Add(ascii ? "alpha_num:ascii" : "alpha_num");
    public StringValidationRule Ascii() => Add("ascii");
    public StringValidationRule Between(int min, int max) => Add("between:" + Text(min) + "," + Text(max));
    public StringValidationRule DoesntEndWith(params string[] values) => Add("doesnt_end_with:" + string.Join(',', values));
    public StringValidationRule DoesntStartWith(params string[] values) => Add("doesnt_start_with:" + string.Join(',', values));
    public StringValidationRule EndsWith(params string[] values) => Add("ends_with:" + string.Join(',', values));
    public StringValidationRule Exactly(int value) => Add("size:" + Text(value));
    public StringValidationRule Lowercase() => Add("lowercase");
    public StringValidationRule Max(int value) => Add("max:" + Text(value));
    public StringValidationRule Min(int value) => Add("min:" + Text(value));
    public StringValidationRule StartsWith(params string[] values) => Add("starts_with:" + string.Join(',', values));
    public StringValidationRule Uppercase() => Add("uppercase");
    public StringValidationRule When(bool condition, Action<StringValidationRule> callback, Action<StringValidationRule>? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (condition) callback(this); else fallback?.Invoke(this);
        return this;
    }
    public StringValidationRule Unless(bool condition, Action<StringValidationRule> callback, Action<StringValidationRule>? fallback = null) => When(!condition, callback, fallback);
    public override string ToString() => string.Join('|', constraints.Distinct(StringComparer.Ordinal));
    private static string Text(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
