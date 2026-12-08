using System.Globalization;
using System.Numerics;

namespace LaravelDotnet.Support;

public static class Number
{
    private static readonly AsyncLocal<CultureInfo?> Locale = new();

    public static long Trim(long number) => number;

    public static object Trim(double number)
    {
        if (double.IsFinite(number) && Math.Truncate(number) == number &&
            long.TryParse(number.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var integer))
            return integer;
        return number;
    }
    private static readonly AsyncLocal<string?> CurrencyCode = new();

    public static string Percentage(double number, int precision = 0, int? maxPrecision = null, string? locale = null)
    {
        var culture = CultureInfo.GetCultureInfo(locale ?? DefaultLocale);
        var magnitude = Format(Math.Abs(number), precision, maxPrecision, culture.Name);
        var negative = number < 0 && magnitude != Format(0, precision, maxPrecision, culture.Name);
        // Let the culture supply the order and spacing of the sign and percent symbol.
        var pattern = (negative ? -0.01m : 0.01m).ToString("P0", culture);
        return pattern.Replace("1", magnitude, StringComparison.Ordinal);
    }
    private static readonly string[] FileSizeUnits = ["B", "KB", "MB", "GB", "TB", "PB", "EB", "ZB", "YB"];
    private static readonly string[] LongUnits = ["", " thousand", " million", " billion", " trillion", " quadrillion"];
    private static readonly string[] ShortUnits = ["", "K", "M", "B", "T", "Q"];

    public static string Abbreviate(double number, int precision = 0, int? maxPrecision = null) =>
        ForHumans(number, precision, maxPrecision, abbreviate: true);

    public static string ForHumans(double number, int precision = 0, int? maxPrecision = null, bool abbreviate = false)
    {
        if (!double.IsFinite(number)) return Format(number, precision, maxPrecision);
        var units = abbreviate ? ShortUnits : LongUnits;
        var magnitude = Math.Abs(number);
        var suffix = "";
        while (magnitude >= 1e15)
        {
            magnitude /= 1e15;
            suffix += units[^1];
        }

        var unit = 0;
        var divisor = 1d;
        while (magnitude >= divisor * 1000)
        {
            divisor *= 1000;
            unit++;
        }
        var formatted = Format(magnitude / divisor, precision, maxPrecision);
        if (formatted == Format(1000, precision, maxPrecision))
        {
            formatted = Format(magnitude / (divisor * 1000), precision, maxPrecision);
            unit++;
        }
        var sign = number < 0 && formatted != Format(0, precision, maxPrecision) ? "-" : "";
        return sign + formatted + units[unit] + suffix;
    }

    public static string FileSize(double bytes, int precision = 0, int? maxPrecision = null)
    {
        var unit = 0;
        if (double.IsFinite(bytes))
        {
            while (unit < FileSizeUnits.Length - 1 && Math.Abs(bytes) / 1024 > 0.9)
            {
                bytes /= 1024;
                unit++;
            }
        }
        return $"{Format(bytes, precision, maxPrecision)} {FileSizeUnits[unit]}";
    }

    public static string DefaultLocale => Locale.Value?.Name ?? "en";

    public static void UseLocale(string locale) => Locale.Value = CultureInfo.GetCultureInfo(locale);

    public static string DefaultCurrency => CurrencyCode.Value ?? "USD";

    public static void UseCurrency(string currency) => CurrencyCode.Value = currency;

    public static T WithLocale<T>(string locale, Func<T> callback) =>
        WithDefault(Locale, CultureInfo.GetCultureInfo(locale), callback);

    public static T WithCurrency<T>(string currency, Func<T> callback) =>
        WithDefault(CurrencyCode, currency, callback);

    private static TResult WithDefault<TValue, TResult>(AsyncLocal<TValue?> slot, TValue value, Func<TResult> callback)
        where TValue : class
    {
        var previous = slot.Value;
        slot.Value = value;
        try
        {
            return callback();
        }
        finally
        {
            slot.Value = previous;
        }
    }

    public static string Format<T>(T number, int? precision = null, int? maxPrecision = null, string? locale = null)
        where T : INumber<T>
    {
        var culture = CultureInfo.GetCultureInfo(locale ?? DefaultLocale);
        var digits = maxPrecision ?? precision ?? 3;
        ArgumentOutOfRangeException.ThrowIfNegative(digits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(digits, 999);
        var format = "N" + digits.ToString(CultureInfo.InvariantCulture);
        var text = number.ToString(format, culture);
        if (!T.IsFinite(number)) return text;
        if (T.IsNegative(number))
        {
            var zero = T.Zero.ToString(format, culture);
            if (text.Replace(culture.NumberFormat.NegativeSign, "", StringComparison.Ordinal) == zero) text = zero;
        }
        if (digits == 0 || (precision.HasValue && !maxPrecision.HasValue)) return text;

        var separator = culture.NumberFormat.NumberDecimalSeparator;
        var point = text.LastIndexOf(separator, StringComparison.Ordinal);
        if (point < 0) return text;
        var end = text.Length;
        while (end > point + separator.Length && text[end - 1] == '0') end--;
        return end == point + separator.Length ? text[..point] : text[..end];
    }

    public static IReadOnlyList<(double Lower, double Upper)> Pairs(double to, double by, double start = 0, double offset = 1)
    {
        if (!double.IsFinite(to)) throw new ArgumentOutOfRangeException(nameof(to));
        if (!double.IsFinite(start)) throw new ArgumentOutOfRangeException(nameof(start));
        if (!double.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
        if (by == 0 || !double.IsFinite(by)) throw new ArgumentOutOfRangeException(nameof(by));

        var step = Math.Abs(by);
        var pairs = new List<(double Lower, double Upper)>();
        var lower = start;
        while (lower < to)
        {
            var next = lower + step;
            if (next == lower) throw new ArgumentOutOfRangeException(nameof(by), "The step is too small to advance the range.");
            pairs.Add((lower, Math.Min(next - offset, to)));
            lower = next;
        }
        if (pairs.Count > 0 && lower == to && pairs[^1].Upper < to) pairs.Add((to, to));
        return pairs;
    }

    public static T Clamp<T>(T number, T min, T max) where T : INumber<T> =>
        T.Min(T.Max(number, min), max);
}
