using System.Globalization;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal static DateTimeOffset ParseSupportDate(string text, string? format, TimeZoneInfo timezone, TimeProvider clock)
    {
        try
        {
            var now = clock.GetUtcNow();
            now = now.AddTicks(-(now.Ticks % (format is not null && ReferenceEquals(clock, TimeProvider.System) ? TimeSpan.TicksPerSecond : 10)));
            clock = new SupportDateClock(now);
            if (format is not null)
                return new DateFormatRule(format, creation: true).Create(text, now, timezone) ?? throw new FormatException("The date does not match the requested PHP format.");
            if (text.StartsWith('@')) return Support.Date.Timestamp(text[1..]);
            if (Support.Date.NumericTimestamp(text)) return Support.Date.Timestamp(text);
            text = text.Replace('\0', ' ');
            if (text.Any(character => char.IsWhiteSpace(character) && character is not (' ' or '\t' or '\r' or '\n' or '\f' or '\v' or '\u00a0' or '\u202f')))
                throw new FormatException("The date contains an unsupported whitespace character.");
            text = text.Trim();
            var suffix = Regex.Match(text, @"\s+(?<zone>[A-Za-z_]+(?:/[A-Za-z_+-]+)+|[A-Za-z]{2,5})$", RegexOptions.CultureInvariant);
            if (suffix.Success && (suffix.Value.Contains('/') || Support.DateTimezones.Contains(suffix.Groups["zone"].Value) || TimezoneRule.AbbreviationOffset(suffix.Groups["zone"].Value.ToUpperInvariant()) is not null))
            { timezone = Support.Date.ResolveTimeZone(suffix.Groups["zone"].Value); text = text[..suffix.Index]; }
            var military = Regex.Match(text, @"(?<![A-Za-z])(?<zone>[A-IK-Za-ik-z])$", RegexOptions.CultureInvariant);
            if (military.Success) { timezone = Support.Date.ResolveTimeZone(military.Groups["zone"].Value); text = text[..military.Index].TrimEnd(); }
            var shortYear = Regex.Match(text, @"^(?<year>[0-9]{2})-(?<month>[0-9]{2})-(?<day>[0-9]{2})(?=\s|T|$)", RegexOptions.CultureInvariant);
            if (shortYear.Success)
            {
                var year = int.Parse(shortYear.Groups["year"].Value, CultureInfo.InvariantCulture);
                text = (year + (year < 70 ? 2000 : 1900)).ToString(CultureInfo.InvariantCulture) + text[2..];
            }
            if (SupportRelativeDate(text, timezone, clock) is { } relative) return relative;
            if (text.StartsWith('@')) timezone = TimeZoneInfo.Utc;
            else if (Regex.Match(text, @"(?<offset>[Zz]|[+-][0-9]{2}:?[0-9]{2})$", RegexOptions.CultureInvariant) is { Success: true } offset)
                timezone = Support.Date.ResolveTimeZone(offset.Value is "Z" or "z" ? "UTC" : offset.Value);
            var wallNow = Support.DateTimezones.Convert(now, timezone).DateTime;
            // Parse implicit dates as wall-clock fields, then apply the pinned timezone rules.
            var run = new ValidationRun(default, [], new ValidationMessages([], [], [], [])) { TimeZone = TimeZoneInfo.Utc, ResolveNow = () => new DateTimeOffset(wallNow, TimeSpan.Zero) };
            var value = ParseDateText(text, run) ?? throw new FormatException("The input is not a valid date.");
            if (!text.StartsWith('@') && !ExplicitOffsetDatePattern().IsMatch(text))
            {
                return SupportDateAt(new DateTime(value.UtcTicks, DateTimeKind.Unspecified), timezone);
            }
            return Support.DateTimezones.Convert(new DateTimeOffset(value.UtcTicks, TimeSpan.Zero), timezone);
        }
        catch (Exception error) when (error is ArgumentException or OverflowException or TimeZoneNotFoundException or InvalidTimeZoneException)
        { throw new FormatException("The input is not a valid date or date format.", error); }
    }
    private sealed class SupportDateClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private static DateTimeOffset SupportDateAt(DateTime local, TimeZoneInfo timezone)
    {
        return Support.DateTimezones.At(local, timezone);
    }
}
