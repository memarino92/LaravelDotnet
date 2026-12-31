using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Support;

// Carbon interval component and fraction conventions. See LICENSE.carbon.md.
public sealed record CalendarInterval(long Years = 0, long Months = 0, long Days = 0, long Hours = 0,
    long Minutes = 0, long Seconds = 0, long Microseconds = 0, bool Invert = false)
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    public bool IsEmpty => Years == 0 && Months == 0 && Days == 0 && Hours == 0 && Minutes == 0 && Seconds == 0 && Microseconds == 0;
    public long Weeks => Days / 7;
    public long Milliseconds => Microseconds / 1000;
    public TimeSpan ToTimeSpan()
    {
        if (Years != 0 || Months != 0) throw new InvalidOperationException("Calendar years and months require a reference date.");
        return new(checked((Days * TimeSpan.TicksPerDay + Hours * TimeSpan.TicksPerHour + Minutes * TimeSpan.TicksPerMinute + Seconds * TimeSpan.TicksPerSecond + Microseconds * 10) * (Invert ? -1 : 1)));
    }
    public static CalendarInterval? Make(string? value) => value is null ? null : Make(Utf8.GetBytes(value).AsSpan());
    public static CalendarInterval? Make(object? value) => value switch
    {
        CalendarInterval interval => interval with { },
        IntervalUnit unit => FromNumber(1, unit),
        TimeSpan span => new(Days: span.Days, Hours: span.Hours, Minutes: span.Minutes, Seconds: span.Seconds, Microseconds: span.Ticks % TimeSpan.TicksPerSecond / 10),
        byte[] bytes => Make(bytes.AsSpan()),
        string text => Make(text),
        _ => null
    };
    public static CalendarInterval? Make(ReadOnlySpan<byte> value) => MakeBytes(Encoding.Latin1.GetString(value));
    private static CalendarInterval? MakeBytes(string value)
    {
        value = Regex.Replace(value.Trim(' ', '\t', '\n', '\r', '\0', '\v'), @"[\x09-\x0d ]+", " ");
        if (Regex.IsMatch(value, @"^P[T0-9]", RegexOptions.CultureInvariant)) return FromIso(value);
        if (Regex.IsMatch(value, @"^(?:[\t \u00a0]*-?[0-9]+(?:\.[0-9]+)?[\t \u00a0]*[a-z]+)+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return FromStringBytes(value);
        if (TryUnit(value, out var bare)) return FromStringBytes("1 " + bare.ToString());
        var lower = string.Concat(value.Select(character => character is >= 'A' and <= 'Z' ? (char)(character + 32) : character));
        if (lower.Length == 0) throw new FormatException("An empty string is not an interval definition.");
        if (lower is "today" or "midnight" or "noon" || Regex.IsMatch(lower, @"^(?:(?:next|last|this)\s+)?(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday)$", RegexOptions.CultureInvariant)) return null;
        var edge = Regex.Match(lower, @"^(first|last) day of (this|next|last) month$", RegexOptions.CultureInvariant);
        if (edge.Success) return edge.Groups[2].Value == "this" ? null : new(Months: edge.Groups[2].Value == "next" ? 1 : -1);
        if (lower is "tomorrow" or "yesterday") return new(Days: lower == "tomorrow" ? 1 : -1);
        var ago = lower.EndsWith(" ago", StringComparison.Ordinal); if (ago) lower = lower[..^4];
        lower = lower.Replace(',', ' ').Replace(" and ", " ", StringComparison.Ordinal);
        lower = lower.Replace("\u00c2\u00a0", " ", StringComparison.Ordinal).Replace("\u00e2\u0080\u00af", " ", StringComparison.Ordinal);
        lower = lower.Replace("\u00c2\u00b5s", "microseconds", StringComparison.Ordinal);
        lower = Regex.Replace(lower, @"\b(next|last|this)\s+", match => match.Groups[1].Value == "next" ? "1 " : match.Groups[1].Value == "last" ? "-1 " : "0 ");
        if (Regex.IsMatch(lower, @"^(?:\s*[+-]?[0-9]+\s*[a-z]+\s*)+$", RegexOptions.CultureInvariant))
        {
            var result = FromStringBytes(lower);
            if (ago) result = result with { Years = -result.Years, Months = -result.Months, Days = -result.Days, Hours = -result.Hours, Minutes = -result.Minutes, Seconds = -result.Seconds, Microseconds = -result.Microseconds };
            return result.IsEmpty ? null : result;
        }
        throw new FormatException("The input is not a valid calendar interval.");
    }
    internal static IntervalUnit ReadUnit(object value)
    {
        if (value is IntervalUnit unit && Enum.IsDefined(unit)) return unit;
        if (value is string text && TryUnit(text, out unit)) return unit;
        throw new ArgumentException("Unknown interval unit.", nameof(value));
    }
    private static bool TryUnit(string text, out IntervalUnit unit)
    {
        text = text.ToLowerInvariant().TrimEnd('s');
        text = text switch { "centurie" => "century", "millennia" => "millennium", _ => text };
        return Enum.TryParse(text, true, out unit) && Enum.IsDefined(unit) && unit.ToString().Equals(text, StringComparison.OrdinalIgnoreCase);
    }
    public static CalendarInterval FromNumber(double value, IntervalUnit unit)
    {
        if (!Enum.IsDefined(unit)) throw new ArgumentOutOfRangeException(nameof(unit));
        if (!double.IsFinite(value)) return new();
        var formatted = Math.Round(value, 10, MidpointRounding.AwayFromZero).ToString("F10", CultureInfo.InvariantCulture);
        return FromString(formatted + " " + unit);
    }
    public static CalendarInterval FromString(string value) { ArgumentNullException.ThrowIfNull(value); return FromString(Utf8.GetBytes(value).AsSpan()); }
    public static CalendarInterval FromString(ReadOnlySpan<byte> value) => FromStringBytes(Encoding.Latin1.GetString(value));
    private static CalendarInterval FromStringBytes(string value)
    {
        if (value is "" or "0") return new();
        var parts = Regex.Matches(value, @"(-?[0-9]+(?:\.[0-9]+)?)[\t \u00a0]*([^0-9\t \u00a0]*)", RegexOptions.CultureInvariant)
            .Select(match => (Value: double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), Whole: DataNumber.Integer(match.Groups[1].Value, 0, false), Unit: string.Concat(match.Groups[2].Value.Select(character => character is >= 'A' and <= 'Z' ? (char)(character + 32) : character)))).ToList();
        var result = new CalendarInterval();
        long weeks = 0;
        object milliseconds = 0L, microseconds = 0L;
        try
        {
            for (var index = 0; index < parts.Count; index++)
            {
                var (number, exact, name) = parts[index];
                var whole = exact ?? checked((long)number); var fraction = number - whole;
                var rounded = Math.Round(fraction, 6, MidpointRounding.AwayFromZero);
                if (rounded == 1) { fraction = 0; whole++; } else if (rounded == 0) fraction = 0;
                switch (name)
                {
                    case "millennia": case "millennium": result = result with { Years = checked(result.Years + whole * 1000) }; break;
                    case "century": case "centuries": result = result with { Years = checked(result.Years + whole * 100) }; break;
                    case "decade": case "decades": result = result with { Years = checked(result.Years + whole * 10) }; break;
                    case "year": case "years": case "y": case "yr": case "yrs": result = result with { Years = checked(result.Years + whole) }; break;
                    case "quarter": case "quarters": result = result with { Months = checked(result.Months + whole * 3) }; break;
                    case "month": case "months": case "mo": case "mos": result = result with { Months = checked(result.Months + whole) }; break;
                    case "week": case "weeks": case "w": weeks = checked(weeks + whole); Push(7, "d"); break;
                    case "day": case "days": case "d": result = result with { Days = checked(result.Days + whole) }; Push(24, "h"); break;
                    case "hour": case "hours": case "h": result = result with { Hours = checked(result.Hours + whole) }; Push(60, "m"); break;
                    case "minute": case "minutes": case "m": result = result with { Minutes = checked(result.Minutes + whole) }; Push(60, "s"); break;
                    case "second": case "seconds": case "s": result = result with { Seconds = checked(result.Seconds + whole) }; Push(1000, "ms"); break;
                    case "millisecond": case "milliseconds": case "milli": case "millis": case "ms": milliseconds = AddNumber(milliseconds, whole); if (fraction != 0) microseconds = AddNumber(microseconds, Math.Round(fraction * 1000, MidpointRounding.AwayFromZero)); break;
                    case "microsecond": case "microseconds": case "micro": case "micros": case "\u00c2\u00b5s": microseconds = AddNumber(microseconds, whole); break;
                    default: throw new FormatException("Unknown interval part.");
                }
                void Push(double factor, string unit) { if (fraction != 0) parts.Add((fraction * factor, null, unit)); }
            }
            var days = checked((weeks > 0 ? weeks * 7 : 0) + (result.Days > 0 ? result.Days : 0));
            if (weeks < 0) days = checked(weeks * 7);
            if (result.Days < 0) days = result.Days;
            return result with { Days = days, Microseconds = MicrosecondValue(AddNumber(MultiplyNumber(milliseconds, 1000), microseconds)) };
        }
        catch (OverflowException error) { throw new FormatException("The interval is outside the component range.", error); }
    }
    private static object AddNumber(object left, object right)
    {
        if (left is long a && right is long b) { try { return checked(a + b); } catch (OverflowException) { } }
        return Convert.ToDouble(left, CultureInfo.InvariantCulture) + Convert.ToDouble(right, CultureInfo.InvariantCulture);
    }
    private static object MultiplyNumber(object value, long factor)
    {
        if (value is long integer) { try { return checked(integer * factor); } catch (OverflowException) { } }
        return Convert.ToDouble(value, CultureInfo.InvariantCulture) * factor;
    }
    private static long MicrosecondValue(object value)
    {
        var microseconds = Convert.ToDouble(value, CultureInfo.InvariantCulture); var fraction = microseconds / 1000000; var magnitude = Math.Abs(microseconds);
        if (Math.Abs(fraction * 1000000) < magnitude && Math.Floor(magnitude) == magnitude)
        {
            var midpoint = (magnitude + 0.5) / 1000000;
            if (Math.Floor(midpoint * 1000000) == magnitude) fraction = fraction < 0 ? -midpoint : midpoint;
        }
        return DataNumber.Integer(Math.Round(fraction * 1000000, MidpointRounding.AwayFromZero), 0, false) ?? 0;
    }
    private static CalendarInterval FromIso(string value)
    {
        var match = Regex.Match(value, @"^P(?:(?<y>[+-]?[0-9]*(?:\.[0-9]+)?)Y)?(?:(?<mo>[+-]?[0-9]*(?:\.[0-9]+)?)M)?(?:(?<w>[+-]?[0-9]*(?:\.[0-9]+)?)W)?(?:(?<d>[+-]?[0-9]*(?:\.[0-9]+)?)D)?(?:T(?:(?<h>[+-]?[0-9]*(?:\.[0-9]+)?)H)?(?:(?<mi>[+-]?[0-9]*(?:\.[0-9]+)?)M)?(?:(?<s>[+-]?[0-9]*(?:\.[0-9]+)?)S)?)?$", RegexOptions.CultureInvariant);
        if (!match.Success || value == "P") throw new FormatException("The input is not an ISO interval.");
        if (!value.Contains('.'))
        {
            try
            {
                long Integer(string name) => match.Groups[name].Value is "" or "+" or "-" ? 0 : checked((long)double.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture));
                var weeks = Integer("w"); var days = Integer("d"); var totalDays = checked(weeks * 7 + days);
                if (weeks < 0) totalDays = checked(weeks * 7);
                if (days < 0) totalDays = days;
                return new(Integer("y"), Integer("mo"), totalDays, Integer("h"), Integer("mi"), Integer("s"));
            }
            catch (OverflowException error) { throw new FormatException("The interval is outside the component range.", error); }
        }
        double Part(string name) => match.Groups[name].Value is "" or "+" or "-" ? 0 : double.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture);
        var result = FromString(Part("y").ToString("F10", CultureInfo.InvariantCulture) + " years " + Part("mo").ToString("F10", CultureInfo.InvariantCulture) + " months " + (Part("w") * 7 + Part("d")).ToString("F10", CultureInfo.InvariantCulture) + " days " + Part("h").ToString("F10", CultureInfo.InvariantCulture) + " hours " + Part("mi").ToString("F10", CultureInfo.InvariantCulture) + " minutes " + Math.Truncate(Part("s")).ToString(CultureInfo.InvariantCulture) + " seconds");
        var fraction = match.Groups["s"].Value.Split('.').Skip(1).FirstOrDefault() ?? "";
        return result with { Microseconds = result.Microseconds + (fraction.Length == 0 ? 0 : long.Parse(fraction[..Math.Min(6, fraction.Length)].PadRight(6, '0'), CultureInfo.InvariantCulture)) };
    }
}
