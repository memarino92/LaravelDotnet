using System.Globalization;
using System.Text;

namespace LaravelDotnet.Validation;

internal static class PhpDateFormatter
{
    internal static string Format(object value, string format)
    {
        var utcName = value is DateOnly || value is DateTime { Kind: not DateTimeKind.Local };
        var date = value switch
        {
            DateOnly day => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            DateTime time when time.Kind == DateTimeKind.Local => new DateTimeOffset(time),
            DateTime time => new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), TimeSpan.Zero),
            DateTimeOffset time => time,
            _ => throw new ArgumentException("Date bounds must be strings, DateOnly, DateTime or DateTimeOffset values.", nameof(value))
        };
        var culture = CultureInfo.InvariantCulture;
        string Number(long number, int width = 0) => number.ToString(width == 0 ? "0" : "D" + width.ToString(culture), culture);
        var offsetMinutes = (int)date.Offset.TotalMinutes;
        var sign = offsetMinutes < 0 ? "-" : "+";
        var offset = sign + Number(Math.Abs(offsetMinutes) / 60, 2) + Number(Math.Abs(offsetMinutes) % 60, 2);
        var colonOffset = offset.Insert(3, ":");
        var result = new StringBuilder();
        for (var index = 0; index < format.Length; index++)
        {
            var token = format[index];
            if (token == '\\')
            {
                result.Append(++index < format.Length ? format[index] : '\0');
                continue;
            }
            result.Append(token switch
            {
                'd' => Number(date.Day, 2), 'j' => Number(date.Day), 'D' => date.ToString("ddd", culture), 'l' => date.ToString("dddd", culture),
                'N' => Number(date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek), 'w' => Number((int)date.DayOfWeek),
                'S' => date.Day % 100 is 11 or 12 or 13 ? "th" : (date.Day % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" },
                'z' => Number(date.DayOfYear - 1), 'W' => Number(ISOWeek.GetWeekOfYear(date.DateTime), 2),
                'F' => date.ToString("MMMM", culture), 'M' => date.ToString("MMM", culture), 'm' => Number(date.Month, 2), 'n' => Number(date.Month),
                't' => Number(DateTime.DaysInMonth(date.Year, date.Month)), 'L' => DateTime.IsLeapYear(date.Year) ? "1" : "0",
                'o' => Number(ISOWeek.GetYear(date.DateTime), 4), 'Y' or 'x' => Number(date.Year, 4), 'X' => "+" + Number(date.Year, 4), 'y' => Number(date.Year % 100, 2),
                'a' => date.Hour < 12 ? "am" : "pm", 'A' => date.Hour < 12 ? "AM" : "PM",
                'B' => Number((long)((Math.Floor(date.UtcDateTime.TimeOfDay.TotalSeconds) + 3600) % 86400 / 86.4), 3),
                'g' => Number(date.Hour % 12 == 0 ? 12 : date.Hour % 12), 'G' => Number(date.Hour),
                'h' => Number(date.Hour % 12 == 0 ? 12 : date.Hour % 12, 2), 'H' => Number(date.Hour, 2),
                'i' => Number(date.Minute, 2), 's' => Number(date.Second, 2),
                'u' => Number(date.Ticks % TimeSpan.TicksPerSecond / 10, 6), 'v' => Number(date.Millisecond, 3),
                'e' => utcName ? "UTC" : colonOffset, 'T' => utcName ? "UTC" : "GMT" + offset,
                'I' => "0", 'O' => offset, 'P' => colonOffset, 'p' => offsetMinutes == 0 ? "Z" : colonOffset,
                'Z' => Number((long)date.Offset.TotalSeconds), 'U' => Number(date.ToUnixTimeSeconds()),
                'c' => date.ToString("yyyy-MM-dd'T'HH:mm:ss", culture) + colonOffset,
                'r' => date.ToString("ddd, dd MMM yyyy HH:mm:ss", culture) + " " + offset,
                _ => token.ToString()
            });
        }
        return result.ToString();
    }
}
