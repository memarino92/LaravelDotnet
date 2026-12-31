using System.Numerics;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Composes Laravel numeric declarations, preserving order and removing identical constraints.</summary>
public sealed class NumericValidationRule(bool strict = false) : INativeRuleBundle
{
    private readonly List<string> constraints = [strict ? "numeric:strict" : "numeric"];
    private NumericValidationRule Add(string rule) { constraints.Add(rule); return this; }
    public NumericValidationRule Between<TMin, TMax>(TMin min, TMax max) where TMin : INumber<TMin> where TMax : INumber<TMax> =>
        Add("between:" + NumberText(min) + "," + NumberText(max));
    public NumericValidationRule Decimal(int min, int? max = null) => Add("decimal:" + Text(min) + (max is null ? "" : "," + Text(max.Value)));
    public NumericValidationRule Different(string field) => Add("different:" + field);
    public NumericValidationRule Digits(int length) => Integer().Add("digits:" + Text(length));
    public NumericValidationRule DigitsBetween(int min, int max) => Integer().Add("digits_between:" + Text(min) + "," + Text(max));
    public NumericValidationRule GreaterThan(string field) => Add("gt:" + field);
    public NumericValidationRule GreaterThanOrEqualTo(string field) => Add("gte:" + field);
    public NumericValidationRule Integer(bool strict = false) => Add(strict ? "integer:strict" : "integer");
    public NumericValidationRule LessThan(string field) => Add("lt:" + field);
    public NumericValidationRule LessThanOrEqualTo(string field) => Add("lte:" + field);
    public NumericValidationRule Max<T>(T value) where T : INumber<T> => Add("max:" + NumberText(value));
    public NumericValidationRule MaxDigits(int value) => Add("max_digits:" + Text(value));
    public NumericValidationRule Min<T>(T value) where T : INumber<T> => Add("min:" + NumberText(value));
    public NumericValidationRule MinDigits(int value) => Add("min_digits:" + Text(value));
    public NumericValidationRule MultipleOf<T>(T value) where T : INumber<T> => Add("multiple_of:" + NumberText(value));
    public NumericValidationRule Same(string field) => Add("same:" + field);
    public NumericValidationRule Exactly(int value) => Integer().Add("size:" + Text(value));
    public NumericValidationRule When(bool condition, Action<NumericValidationRule> callback, Action<NumericValidationRule>? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (condition) callback(this); else fallback?.Invoke(this);
        return this;
    }
    public NumericValidationRule Unless(bool condition, Action<NumericValidationRule> callback, Action<NumericValidationRule>? fallback = null) => When(!condition, callback, fallback);
    public override string ToString() => string.Join('|', constraints.Distinct(StringComparer.Ordinal));
    private static string Text(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static string NumberText<T>(T value) where T : INumber<T> => value switch
    {
        double number => PhpNumber.FloatText(number),
        float number => PhpNumber.FloatText(number),
        _ => Str.StringValue(value)
    };
}
