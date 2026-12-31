using System.Globalization;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private static DateTimeOffset? SupportRelativeDate(string text, TimeZoneInfo timezone, TimeProvider clock)
    {
        var now = clock.GetUtcNow(); var local = Support.DateTimezones.Convert(now, timezone).DateTime;
        var lower = text.ToLowerInvariant();
        if (lower is "" or "now") return Support.DateTimezones.Convert(now, timezone);
        if (lower is "today" or "midnight" or "tomorrow" or "yesterday" or "noon")
            return SupportDateAt(local.Date.AddDays(lower == "tomorrow" ? 1 : lower == "yesterday" ? -1 : 0).AddHours(lower == "noon" ? 12 : 0), timezone);
        var week = Regex.Match(lower, @"^(next|last|this) week$", RegexOptions.CultureInvariant);
        if (week.Success)
            return SupportDateAt(local.AddDays(-((int)local.DayOfWeek + 6) % 7 + (week.Groups[1].Value == "next" ? 7 : week.Groups[1].Value == "last" ? -7 : 0)), timezone);
        var edge = Regex.Match(lower, @"^(first|last) day of (?:(next|last|this) month|([a-z]+) ([0-9]{4}))$", RegexOptions.CultureInvariant);
        if (edge.Success)
        {
            DateTime start;
            if (edge.Groups[2].Success) start = local.AddDays(1 - local.Day).AddMonths(edge.Groups[2].Value == "next" ? 1 : edge.Groups[2].Value == "last" ? -1 : 0);
            else
            {
                var month = Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.MonthNames, value => value.Equals(edge.Groups[3].Value, StringComparison.OrdinalIgnoreCase)) + 1;
                if (month == 0) return null;
                start = new(int.Parse(edge.Groups[4].Value, CultureInfo.InvariantCulture), month, 1);
            }
            return SupportDateAt(edge.Groups[1].Value == "first" ? start : start.AddMonths(1).AddDays(-1), timezone);
        }
        var dayClock = Regex.Match(lower, @"^(today|tomorrow|yesterday) (noon|midnight|[0-9]{1,2}:[0-9]{2}(?::[0-9]{2})?)$", RegexOptions.CultureInvariant);
        if (dayClock.Success)
        {
            var time = dayClock.Groups[2].Value switch { "noon" => new TimeOnly(12, 0), "midnight" => TimeOnly.MinValue, var value => TimeOnly.Parse(value, CultureInfo.InvariantCulture) };
            return SupportDateAt(local.Date.AddDays(dayClock.Groups[1].Value == "tomorrow" ? 1 : dayClock.Groups[1].Value == "yesterday" ? -1 : 0).Add(time.ToTimeSpan()), timezone);
        }
        var combined = Regex.Match(text, @"^(?<date>[0-9]{4}-[0-9]{1,2}-[0-9]{1,2}(?:[ T][0-9]{1,2}:[0-9]{2}(?::[0-9]{2})?)?)\s+(?<relative>[+-][0-9].*)$", RegexOptions.CultureInvariant);
        if (combined.Success)
        {
            local = ParseSupportDate(combined.Groups["date"].Value, null, timezone, clock).DateTime;
            lower = combined.Groups["relative"].Value.ToLowerInvariant();
        }
        var ago = lower.EndsWith(" ago", StringComparison.Ordinal); if (ago) lower = lower[..^4].TrimEnd();
        var tokens = Regex.Matches(lower, @"(?<number>[+-]?[0-9]+)\s*(?<unit>years?|months?|weeks?|days?|hours?|minutes?|seconds?)", RegexOptions.CultureInvariant);
        var end = 0; var years = 0; var months = 0; long days = 0, hours = 0, minutes = 0, seconds = 0;
        foreach (Match token in tokens)
        {
            if (lower[end..token.Index].Trim().Length != 0) return null;
            var count = long.Parse(token.Groups["number"].Value, CultureInfo.InvariantCulture) * (ago ? -1 : 1);
            switch (token.Groups["unit"].Value.TrimEnd('s'))
            {
                case "year": years = checked(years + (int)count); break;
                case "month": months = checked(months + (int)count); break;
                case "week": days = checked(days + count * 7); break;
                case "day": days = checked(days + count); break;
                case "hour": hours = checked(hours + count); break;
                case "minute": minutes = checked(minutes + count); break;
                default: seconds = checked(seconds + count); break;
            }
            end = token.Index + token.Length;
        }
        if (end == 0 || lower[end..].Trim().Length != 0) return null;
        var shifted = new DateTime(local.Year, local.Month, 1).AddMonths(checked(years * 12 + months)).AddDays(local.Day - 1).Add(local.TimeOfDay).AddDays(days).AddHours(hours).AddMinutes(minutes).AddSeconds(seconds);
        return SupportDateAt(shifted, timezone);
    }
}
