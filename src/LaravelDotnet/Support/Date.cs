using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using LaravelDotnet.Validation;

namespace LaravelDotnet.Support;

/// <summary>PHP-style date creation using immutable CLR dates and execution-flow-local settings.</summary>
public static class Date
{
    private static readonly AsyncLocal<TimeProvider?> Clock = new();
    private static readonly AsyncLocal<TimeZoneInfo?> Zone = new();
    public static TimeProvider? SetTimeProvider(TimeProvider? clock) { var previous = Clock.Value; Clock.Value = clock; return previous; }
    public static TimeZoneInfo? SetTimeZone(TimeZoneInfo? timezone) { var previous = Zone.Value; Zone.Value = timezone; return previous; }
    public static DateTimeOffset Parse(string? value = null, string? format = null, object? timezone = null)
    {
        try { return JsonValidator.ParseSupportDate(value ?? "", format, ResolveTimeZone(timezone), Clock.Value ?? TimeProvider.System); }
        catch (Exception error) when (error is ArgumentException or OverflowException or TimeZoneNotFoundException or InvalidTimeZoneException)
        { throw new FormatException("The input is not a valid date or timezone.", error); }
    }
    public static DateTimeOffset Parse(ReadOnlySpan<byte> value, string? format = null, object? timezone = null)
    {
        try { return Parse(format is null && value.Length > 0 && value[0] == (byte)'@' ? Encoding.Latin1.GetString(value) : new UTF8Encoding(false, true).GetString(value), format, timezone); }
        catch (DecoderFallbackException error) { throw new FormatException("The input is not a valid date string.", error); }
    }
    public static DateTimeOffset CreateFromFormat(string format, string value, object? timezone = null) => Parse(value, format, timezone);
    public static DateTimeOffset Parse(object? value, string? format = null, object? timezone = null)
    {
        if (value is null or string) return Parse((string?)value, format, timezone);
        if (value is byte[] bytes) return Parse(bytes.AsSpan(), format, timezone);
        if (value is Stringable text) return Parse(text.ToBytes().AsSpan(), format, timezone);
        if (value is CalendarInterval interval)
        {
            var parts = new (long Value, string Unit)[] { (interval.Years, "years"), (interval.Months, "months"), (interval.Days, "days"), (interval.Hours, "hours"), (interval.Minutes, "minutes"), (interval.Seconds, "seconds") };
            var description = string.Join(" ", parts.Where(part => part.Value != 0).Select(part => part.Value.ToString(CultureInfo.InvariantCulture) + " " + part.Unit));
            return Parse(description.Length == 0 ? "0 seconds" : description, format, timezone);
        }
        if (format is not null && Arr.Accessible(value)) return Parse("Array", format, timezone);
        if (value is DateTime date) value = new DateTimeOffset(date);
        if (value is DateTimeOffset instant)
        {
            if (format is not null) throw new ArgumentException("Formatted date creation requires a scalar string.", nameof(value));
            return timezone is null or false ? instant : DateTimezones.Convert(instant, ResolveTimeZone(timezone));
        }
        if (value is bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal)
        {
            if (format is not null) return Parse(DataString.Read(value, false), format, timezone);
            var number = value switch { true => "1", false => "0", float or double or decimal => Math.Round(Convert.ToDouble(value, CultureInfo.InvariantCulture), 6, MidpointRounding.AwayFromZero).ToString("F6", CultureInfo.InvariantCulture), _ => Convert.ToString(value, CultureInfo.InvariantCulture)! };
            return Parse("@" + number, timezone: timezone);
        }
        throw new ArgumentException("The value cannot be interpreted as a date.", nameof(value));
    }
    internal static bool NumericTimestamp(string value) => !Regex.IsMatch(value, @"\A[0-9]{1,14}\z", RegexOptions.CultureInvariant) && Regex.IsMatch(value, @"\A[ \t\r\n\f\v]*[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?[ \t\r\n\f\v]*\z", RegexOptions.CultureInvariant);
    internal static DateTimeOffset Timestamp(string value)
    {
        try
        {
            if (NumericTimestamp(value) && value.Contains('e', StringComparison.OrdinalIgnoreCase)) value = Math.Round(double.Parse(value, CultureInfo.InvariantCulture), 6, MidpointRounding.AwayFromZero).ToString("F6", CultureInfo.InvariantCulture);
            var sign = value.StartsWith('-') ? -1 : 1;
            decimal integer = 0; double fraction = 0;
            foreach (var chunk in Regex.Split(value, @"[^0-9.]+", RegexOptions.CultureInvariant))
            {
                var pieces = chunk.Split('.');
                if (pieces[0].Length > 0) integer += decimal.Parse(pieces[0], CultureInfo.InvariantCulture);
                if (pieces.Length > 1) fraction += double.Parse("0." + pieces[1], CultureInfo.InvariantCulture);
            }
            var overflow = Math.Floor(fraction); integer += (decimal)overflow; fraction -= overflow;
            var microseconds = sign * (integer * 1000000 + (decimal)Math.Round(fraction * 1000000, MidpointRounding.AwayFromZero));
            return new DateTimeOffset(checked(DateTime.UnixEpoch.Ticks + (long)(microseconds * 10)), TimeSpan.Zero);
        }
        catch (Exception error) when (error is ArgumentException or OverflowException)
        { throw new FormatException("The timestamp is outside the CLR calendar range.", error); }
    }
    internal static TimeZoneInfo ResolveTimeZone(object? timezone)
    {
        if (timezone is null or false) return Zone.Value ?? TimeZoneInfo.Utc;
        if (timezone is TimeZoneInfo info) return info;
        var name = timezone switch { Enum member => EnumNames.Key(member), string text => text, true => "1", byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal => Convert.ToString(timezone, CultureInfo.InvariantCulture)!, _ => throw new ArgumentException("A date timezone must be a name or TimeZoneInfo.", nameof(timezone)) };
        if (!JsonValidator.TimezoneRule.TryFixedOffset(name, out var seconds))
        {
            if (double.TryParse(name, NumberStyles.Float, CultureInfo.InvariantCulture, out var hours)) seconds = checked((int)(hours * 3600));
            else if (JsonValidator.TimezoneRule.AbbreviationOffset(name.ToUpperInvariant()) is { } abbreviation) seconds = abbreviation;
            else
            {
                if (DateTimezones.Contains(name)) return TimeZoneInfo.CreateCustomTimeZone(name, TimeSpan.Zero, name, name);
                return TimeZoneInfo.FindSystemTimeZoneById(name);
            }
        }
        return TimeZoneInfo.CreateCustomTimeZone(name, TimeSpan.FromSeconds(seconds), name, name);
    }
}
