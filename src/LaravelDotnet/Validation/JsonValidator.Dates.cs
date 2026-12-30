using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private readonly record struct ParsedDate(long UtcTicks)
    {
        public long UnixSeconds => (long)Math.Floor((decimal)(UtcTicks - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerSecond);
    }

    private static Segment[] DateComparisonPath(Rule kind, string reference) => kind == Rule.DateEquals
        ? reference.Split('.').Select(part => new Segment(part, false)).ToArray() : ParsePath(reference);
    private static Rule DateComparisonKind(string name) => name switch
    {
        "date_equals" => Rule.DateEquals, "before" => Rule.BeforeDate, "before_or_equal" => Rule.BeforeOrEqualDate,
        "after" => Rule.AfterDate, "after_or_equal" => Rule.AfterOrEqualDate, _ => throw new ArgumentException("Unknown date comparison.", nameof(name))
    };
    private static ParsedDate? ParseComparisonDate(JsonElement value, ValidationRun run, DateFormatRule? format, object? native) => FilePolicy.NativePlain(native) switch
    {
        DateTimeOffset date => new(date.UtcTicks),
        DateTime date => date.Kind == DateTimeKind.Unspecified ? LocalDate(date, run.TimeZone) : new(new DateTimeOffset(date).UtcTicks),
        DateOnly date => LocalDate(date.ToDateTime(TimeOnly.MinValue), run.TimeZone),
        _ => ParseDate(value, run, format)
    };
    private static string? DateComparisonError(Check check, Field field, string[] path, JsonElement value, ValidationRun run)
    {
        if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) return DateFailure();
        var otherPath = ResolveOtherPath(check.Others![0], field, path);
        var parameter = string.Join('.', otherPath);
        var nullParameter = check.Kind == Rule.DateEquals && check.MessageParameters is { Length: > 0 } arguments && arguments[0] is null;
        var protectedReference = check.Kind == Rule.DateEquals && otherPath.Any(part => part.Contains('*'));
        JsonElement OtherValue() => nullParameter ? run.Root : protectedReference ? default : ReadPath(run.Root, otherPath);
        object? OtherNative() => nullParameter ? run.NativeRoot : protectedReference ? null : ReadNativeValue(run.NativeRoot, otherPath);
        var format = field.Rules.FirstOrDefault(rule => rule.DateFormat is not null)?.DateFormat ?? field.NativeDateFormat;
        var first = ParseComparisonDate(value, run, format, ReadNativeValue(run.NativeRoot, path));
        ParsedDate? second;
        if (format is not null)
        {
            var otherField = run.Resolved.FirstOrDefault(item => item.Path.AsSpan().SequenceEqual(otherPath))?.Field;
            var otherFormat = otherField?.Rules.FirstOrDefault(rule => rule.DateFormat is not null)?.DateFormat ?? otherField?.NativeDateFormat ?? format;
            second = nullParameter ? null : ParseDateText(parameter, run, otherFormat);
            if (second is null)
            {
                var otherValue = OtherValue();
                // Laravel's formatted branch ignores an absent/null comparison field.
                var nativeOther = OtherNative();
                if (otherValue.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined && nativeOther is null) return null;
                second = ParseComparisonDate(otherValue, run, otherFormat, nativeOther);
            }
            if (first is null || second is null) return DateFailure();
        }
        else second = (nullParameter ? null : ParseDateText(parameter, run)) ?? ParseComparisonDate(OtherValue(), run, null, OtherNative());

        long? a = format is null ? first?.UnixSeconds : first?.UtcTicks;
        long? b = format is null ? second?.UnixSeconds : second?.UtcTicks;
        // PHP compares null and numeric timestamps as booleans for ordered comparisons.
        var comparison = a.HasValue && b.HasValue ? a.Value.CompareTo(b.Value) :
            (a.HasValue && a.Value != 0).CompareTo(b.HasValue && b.Value != 0);
        var passes = check.Kind switch
        {
            Rule.DateEquals => a == b,
            Rule.BeforeDate => comparison < 0, Rule.BeforeOrEqualDate => comparison <= 0,
            Rule.AfterDate => comparison > 0, Rule.AfterOrEqualDate => comparison >= 0, _ => false
        };
        return passes ? null : DateFailure();

        string DateFailure()
        {
            var label = run.Messages.Display(ResolveOtherPath(check.Others![0], field, path));
            return check.Kind switch
            {
                Rule.DateEquals => $"must be a date equal to {label}.",
                Rule.BeforeDate => $"must be a date before {label}.",
                Rule.BeforeOrEqualDate => $"must be a date before or equal to {label}.",
                Rule.AfterDate => $"must be a date after {label}.",
                _ => $"must be a date after or equal to {label}."
            };
        }
    }

    private static ParsedDate? ParseDate(JsonElement value, ValidationRun run, DateFormatRule? format = null)
    {
        if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) return null;
        var text = ScalarText(value);
        if (format?.ParseFirst(text, run) is { } formatted) return formatted;
        if (value.ValueKind == JsonValueKind.Number && decimal.TryParse(value.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
        {
            try { return new(checked(DateTime.UnixEpoch.Ticks + (long)(seconds * TimeSpan.TicksPerSecond))); }
            catch (OverflowException) { return null; }
        }
        return ParseDateText(text, run);
    }

    private static ParsedDate? ParseDateText(string text, ValidationRun run, DateFormatRule? format = null)
    {
        try { return ParseDateTextCore(text, run, format); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static ParsedDate? ParseDateTextCore(string text, ValidationRun run, DateFormatRule? format)
    {
        if (text.Contains('\0')) return null;
        if (format?.ParseFirst(text, run) is { } formatted) return formatted;
        var localNow = TimeZoneInfo.ConvertTime(run.Now, run.TimeZone).DateTime;
        var trimmed = text.Trim();
        var lowered = trimmed.ToLowerInvariant();
        if (lowered is "" or "now") return new(run.Now.UtcTicks);
        if (lowered is "today" or "midnight" or "yesterday" or "tomorrow" or "noon")
        {
            var date = localNow.Date.AddDays(lowered == "yesterday" ? -1 : lowered == "tomorrow" ? 1 : 0);
            if (lowered == "noon") date = date.AddHours(12);
            return LocalDate(date, run.TimeZone);
        }
        var relative = RelativeDatePattern().Match(lowered);
        if (relative.Success && int.TryParse(relative.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var count))
        {
            if (relative.Groups[3].Success) count = -count;
            try
            {
                var date = relative.Groups[2].Value.TrimEnd('s') switch
                {
                    "year" => localNow.AddDays(1 - localNow.Day).AddYears(count).AddDays(localNow.Day - 1),
                    "month" => localNow.AddDays(1 - localNow.Day).AddMonths(count).AddDays(localNow.Day - 1), "week" => localNow.AddDays(7L * count),
                    "day" => localNow.AddDays(count), "hour" => localNow.AddHours(count), "minute" => localNow.AddMinutes(count),
                    _ => localNow.AddSeconds(count)
                };
                return LocalDate(date, run.TimeZone);
            }
            catch (ArgumentOutOfRangeException) { return null; }
        }
        var weekday = RelativeWeekdayPattern().Match(lowered);
        if (weekday.Success && Enum.TryParse<DayOfWeek>(weekday.Groups[2].Value, true, out var day))
        {
            var direction = weekday.Groups[1].Value == "last" ? -1 : 1;
            var delta = direction > 0 ? ((int)day - (int)localNow.DayOfWeek + 7) % 7 : ((int)localNow.DayOfWeek - (int)day + 7) % 7;
            return LocalDate(localNow.Date.AddDays(direction * (delta == 0 ? 7 : delta)), run.TimeZone);
        }
        if (trimmed.StartsWith('@') && decimal.TryParse(trimmed.AsSpan(1), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var epoch))
        {
            try { return new(checked(DateTime.UnixEpoch.Ticks + (long)(epoch * TimeSpan.TicksPerSecond))); }
            catch (OverflowException) { return null; }
        }
        if (TimeOnlyDatePattern().IsMatch(trimmed)) trimmed = localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " " + trimmed;
        if (CompactClockPattern().IsMatch(trimmed))
        {
            var hour = int.Parse(trimmed.AsSpan(0, 2), CultureInfo.InvariantCulture);
            var minute = int.Parse(trimmed.AsSpan(2, 2), CultureInfo.InvariantCulture);
            var second = trimmed.Length >= 6 ? int.Parse(trimmed.AsSpan(4, 2), CultureInfo.InvariantCulture) : 0;
            if (hour > 23 || minute > 59 || second > 59) return null;
            var year = trimmed.Length == 10 ? int.Parse(trimmed.AsSpan(6, 4), CultureInfo.InvariantCulture) : localNow.Year;
            var compactDate = NormalizeDate(year, localNow.Month, localNow.Day, hour, minute, second, 0);
            return compactDate is { } compact ? LocalDate(compact, run.TimeZone) : null;
        }
        var dayFirst = DayFirstCalendarDatePattern().Match(trimmed);
        if (dayFirst.Success) return ParseCalendarMatch(dayFirst, run);
        if (ExplicitOffsetDatePattern().IsMatch(trimmed) && DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out var offsetDate)) return new(offsetDate.UtcTicks);
        if (DateTime.TryParse(trimmed, DateFormatRule.ParsingCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault, out var absolute))
            return LocalDate(DateTime.SpecifyKind(absolute, DateTimeKind.Unspecified), run.TimeZone);
        if (DateTime.TryParseExact(trimmed, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out absolute)) return LocalDate(absolute, run.TimeZone);
        var numeric = NumericCalendarDatePattern().Match(trimmed);
        if (numeric.Success) return ParseCalendarMatch(numeric, run);
        var english = EnglishCalendarDatePattern().Match(trimmed);
        if (english.Success)
        {
            var month = Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.MonthNames,
                name => name.Equals(english.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) + 1;
            if (month == 0) month = Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames,
                name => name.Equals(english.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) + 1;
            var dayNumber = int.Parse(english.Groups[2].Value, CultureInfo.InvariantCulture);
            if (month > 0 && dayNumber <= 31 && NormalizeDate(int.Parse(english.Groups[3].Value, CultureInfo.InvariantCulture), month, dayNumber, 0, 0, 0, 0) is { } normalized)
                return LocalDate(normalized, run.TimeZone);
        }
        return null;
    }

    private static ParsedDate? ParseCalendarMatch(Match match, ValidationRun run)
    {
        int Number(string key, int fallback) => match.Groups[key].Success ? int.Parse(match.Groups[key].Value, CultureInfo.InvariantCulture) : fallback;
        var year = Number("year", 1970);
        if (match.Groups["year"].Length == 2) year += year < 70 ? 2000 : 1900;
        var month = Number("month", 1); var day = Number("day", 1);
        var hour = Number("hour", 0); var minute = Number("minute", 0); var second = Number("second", 0);
        if (month > 12 || day > 31 || hour > 24 || minute > 59 || second > 60) return null;
        var micros = match.Groups["fraction"].Success ? int.Parse(match.Groups["fraction"].Value.PadRight(6, '0'), CultureInfo.InvariantCulture) : 0;
        if (NormalizeDate(year, month, day, hour, minute, second, micros) is not { } normalized) return null;
        var offset = match.Groups["offset"].Value;
        if (offset is "Z" or "z") return new(normalized.Ticks);
        if (offset.Length == 0) return LocalDate(normalized, run.TimeZone);
        var compact = offset.Replace(":", "");
        var minutes = int.Parse(compact.AsSpan(3, 2), CultureInfo.InvariantCulture);
        if (minutes > 59) return null;
        var secondsOffset = (int.Parse(compact.AsSpan(1, 2), CultureInfo.InvariantCulture) * 60L + minutes) * 60;
        return new(normalized.Ticks - (compact[0] == '-' ? -1 : 1) * secondsOffset * TimeSpan.TicksPerSecond);
    }

    private static DateTime? NormalizeDate(int year, int month, int day, int hour, int minute, int second, int microseconds)
    {
        try
        {
            return new DateTime(year, 1, 1).AddMonths(month - 1).AddDays(day - 1).AddHours(hour).AddMinutes(minute).AddSeconds(second)
                .AddTicks((long)microseconds * 10);
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static ParsedDate LocalDate(DateTime local, TimeZoneInfo zone) => new(local.Ticks - zone.GetUtcOffset(local).Ticks);

    internal static bool NativeCalendarDate(object? value)
    {
        value = FilePolicy.NativePlain(value);
        return value is DateOnly or DateTime or DateTimeOffset || (value is string || NativeNumeric(value)) && IsCalendarDateText(NativeNumberText(value));
    }
    private static bool IsCalendarDate(JsonElement value) => value.ValueKind is JsonValueKind.String or JsonValueKind.Number && IsCalendarDateText(ScalarText(value));
    private static bool IsCalendarDateText(string text)
    {
        text = text.Replace('\0', ' ').Trim(' ', '\t', '\n', '\r', '\v', '\f');
        if (text.StartsWith('@'))
        {
            var point = text.IndexOf('.');
            var seconds = text.AsSpan(1, (point < 0 ? text.Length : point) - 1);
            // date_parse represents Unix input as the epoch plus relative seconds; checkdate sees 1970-01-01.
            return EpochCalendarDatePattern().IsMatch(text) && long.TryParse(seconds, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);
        }
        if (DateTime.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return true;
        var structured = NumericCalendarDatePattern().Match(text);
        if (!structured.Success) structured = DayFirstCalendarDatePattern().Match(text);
        if (structured.Success)
        {
            int Number(string key, int fallback) => structured.Groups[key].Success ? int.Parse(structured.Groups[key].Value, CultureInfo.InvariantCulture) : fallback;
            var year = Number("year", 1970);
            if (structured.Groups["year"].Length == 2) year += year < 70 ? 2000 : 1900;
            if (year < 1 || year > 9999 || Number("month", 1) is < 1 or > 12 || Number("hour", 0) > 24 || Number("minute", 0) > 59 || Number("second", 0) > 60) return false;
            var offset = structured.Groups["offset"].Value.Replace(":", "");
            if (offset.Length > 1 && int.Parse(offset.AsSpan(3, 2), CultureInfo.InvariantCulture) > 59) return false;
            return Number("day", 1) >= 1 && Number("day", 1) <= DateTime.DaysInMonth(year, Number("month", 1));
        }
        // date_parse requires calendar components: a clock or relative expression alone is not a date.
        if (!CalendarComponentsPattern().IsMatch(text)) return false;
        return DateTime.TryParse(text, DateFormatRule.ParsingCulture, DateTimeStyles.AllowWhiteSpaces, out _);
    }

    [GeneratedRegex(@"\A@-?[0-9]+(?:\.[0-9]{1,6})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EpochCalendarDatePattern();
    [GeneratedRegex(@"\A([+-]?[0-9]+)\s+(years?|months?|weeks?|days?|hours?|minutes?|seconds?)(?:\s+(ago))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex RelativeDatePattern();
    [GeneratedRegex(@"\A(next|last)\s+(monday|tuesday|wednesday|thursday|friday|saturday|sunday)\z", RegexOptions.CultureInvariant)]
    private static partial Regex RelativeWeekdayPattern();
    [GeneratedRegex(@"\A[0-9]{1,2}:[0-9]{2}(?::[0-9]{2}(?:\.[0-9]+)?)?(?:\s*[aApP][mM])?(?:Z|[+-][0-9]{2}:?[0-9]{2})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TimeOnlyDatePattern();
    [GeneratedRegex(@"(?:[zZ]|[+-][0-9]{2}:?[0-9]{2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitOffsetDatePattern();
    [GeneratedRegex(@"(?:\b[0-9]{4}[-/.][0-9]{1,2}|\b[0-9]{1,2}[-/.][0-9]{1,2}[-/.][0-9]{2,4}\b|[A-Za-z]+\s+[0-9]{1,2},?\s+[0-9]{4}\b|\b[0-9]{1,2}\s+[A-Za-z]+\s+[0-9]{4}\b)", RegexOptions.CultureInvariant)]
    private static partial Regex CalendarComponentsPattern();
    [GeneratedRegex(@"\A(?:[0-9]{4}|[0-9]{6}|[0-9]{10})\z", RegexOptions.CultureInvariant)]
    private static partial Regex CompactClockPattern();
    [GeneratedRegex(@"\A(?<year>[0-9]{4})-(?<month>[0-9]{1,2})(?:-(?<day>[0-9]{1,2}))?(?:(?:[Tt]|\s+)(?<hour>[0-9]{1,2}):(?<minute>[0-9]{2})(?::(?<second>[0-9]{2})(?:\.(?<fraction>[0-9]{1,6}))?)?)?(?<offset>[Zz]|[+-][0-9]{2}:?[0-9]{2})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumericCalendarDatePattern();
    [GeneratedRegex(@"\A(?<day>[0-9]{1,2})[-.](?<month>[0-9]{1,2})[-.](?<year>[0-9]{2}|[0-9]{4})(?:(?:[Tt]|\s+)(?<hour>[0-9]{1,2}):(?<minute>[0-9]{2})(?::(?<second>[0-9]{2})(?:\.(?<fraction>[0-9]{1,6}))?)?)?(?<offset>[Zz]|[+-][0-9]{2}:?[0-9]{2})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex DayFirstCalendarDatePattern();
    [GeneratedRegex(@"\A([A-Za-z]+)\s+([0-9]{1,2}),?\s+([0-9]{4})\z", RegexOptions.CultureInvariant)]
    private static partial Regex EnglishCalendarDatePattern();
}
