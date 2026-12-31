using System.Text;
using System.Globalization;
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
        try { return Parse(new UTF8Encoding(false, true).GetString(value), format, timezone); }
        catch (DecoderFallbackException error) { throw new FormatException("The input is not a valid date string.", error); }
    }
    public static DateTimeOffset CreateFromFormat(string format, string value, object? timezone = null) => Parse(value, format, timezone);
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
