using System.Text;

namespace LaravelDotnet.Support;

internal static class DataTemporal
{
    private static object? Scalar(object? value) => value switch
    {
        byte[] bytes => Encoding.Latin1.GetString(bytes),
        DateTimeOffset or DateTime => throw new FormatException("A data field date object cannot be converted to a PHP string."),
        _ => value
    };
    internal static DateTimeOffset? Date(object? value, string? format, object? timezone) => Arr.IsEmptyField(Scalar(value)) ? null : Support.Date.Parse(value, format, timezone);
    internal static CalendarInterval? Interval(object? value, object? unit)
    {
        if (Arr.IsEmptyField(Scalar(value))) return null;
        if (unit is null) return CalendarInterval.Make(value);
        var scalar = Scalar(value);
        var numeric = scalar is PhpValueArray array ? array.Count == 0 ? 0d : 1d : scalar is CalendarInterval or DateTimeOffset or DateTime ? 1d : DataNumber.Float(scalar, 0, false) ?? 0;
        return CalendarInterval.FromNumber(numeric, CalendarInterval.ReadUnit(unit));
    }
}
