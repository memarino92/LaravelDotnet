namespace LaravelDotnet.Validation;

/// <summary>Composes Laravel date declarations and formats native date bounds when they are added.</summary>
public sealed class DateValidationRule(string? format = null) : INativeRuleBundle
{
    private string? format = format;
    private readonly List<string> constraints = [];

    public DateValidationRule Format(string format)
    {
        ArgumentNullException.ThrowIfNull(format);
        this.format = format;
        return this;
    }

    public DateValidationRule BeforeToday() => Before("today");
    public DateValidationRule AfterToday() => After("today");
    public DateValidationRule TodayOrBefore() => BeforeOrEqual("today");
    public DateValidationRule TodayOrAfter() => AfterOrEqual("today");
    public DateValidationRule Past() => Before("now");
    public DateValidationRule Future() => After("now");
    public DateValidationRule NowOrPast() => BeforeOrEqual("now");
    public DateValidationRule NowOrFuture() => AfterOrEqual("now");
    public DateValidationRule Before(string date) => Add("before", date);
    public DateValidationRule Before(DateOnly date) => Add("before", date);
    public DateValidationRule Before(DateTime date) => Add("before", date);
    public DateValidationRule Before(DateTimeOffset date) => Add("before", date);
    public DateValidationRule After(string date) => Add("after", date);
    public DateValidationRule After(DateOnly date) => Add("after", date);
    public DateValidationRule After(DateTime date) => Add("after", date);
    public DateValidationRule After(DateTimeOffset date) => Add("after", date);
    public DateValidationRule BeforeOrEqual(string date) => Add("before_or_equal", date);
    public DateValidationRule BeforeOrEqual(DateOnly date) => Add("before_or_equal", date);
    public DateValidationRule BeforeOrEqual(DateTime date) => Add("before_or_equal", date);
    public DateValidationRule BeforeOrEqual(DateTimeOffset date) => Add("before_or_equal", date);
    public DateValidationRule AfterOrEqual(string date) => Add("after_or_equal", date);
    public DateValidationRule AfterOrEqual(DateOnly date) => Add("after_or_equal", date);
    public DateValidationRule AfterOrEqual(DateTime date) => Add("after_or_equal", date);
    public DateValidationRule AfterOrEqual(DateTimeOffset date) => Add("after_or_equal", date);
    public DateValidationRule EqualTo(string date) => Add("date_equals", date);
    public DateValidationRule EqualTo(DateOnly date) => Add("date_equals", date);
    public DateValidationRule EqualTo(DateTime date) => Add("date_equals", date);
    public DateValidationRule EqualTo(DateTimeOffset date) => Add("date_equals", date);

    /// <summary>Accepts strings, DateOnly, DateTime or DateTimeOffset bounds, including mixed types.</summary>
    public DateValidationRule Between(object from, object to) => Range(from, to, inclusive: false);
    public DateValidationRule BetweenOrEqual(object from, object to) => Range(from, to, inclusive: true);
    private DateValidationRule Range(object from, object to, bool inclusive)
    {
        var lower = Bound(from); var upper = Bound(to);
        constraints.Add((inclusive ? "after_or_equal:" : "after:") + lower);
        constraints.Add((inclusive ? "before_or_equal:" : "before:") + upper);
        return this;
    }

    private DateValidationRule Add(string rule, object date) { constraints.Add(rule + ":" + Bound(date)); return this; }
    private string Bound(object date)
    {
        ArgumentNullException.ThrowIfNull(date);
        return date is string text ? text : PhpDateFormatter.Format(date, format ?? "Y-m-d");
    }

    public DateValidationRule When(bool condition, Action<DateValidationRule> callback, Action<DateValidationRule>? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (condition) callback(this); else fallback?.Invoke(this);
        return this;
    }
    public DateValidationRule Unless(bool condition, Action<DateValidationRule> callback, Action<DateValidationRule>? fallback = null) => When(!condition, callback, fallback);
    public override string ToString() => string.Join('|', new[] { format is null ? "date" : "date_format:" + format }.Concat(constraints));
}
