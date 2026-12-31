using System.Globalization;

namespace LaravelDotnet.Support;

internal static class EnumValues<T> where T : struct, Enum
{
    public static T? Read(object? value)
    {
        if (value is null || Arr.Accessible(value)) return null;
        var names = EnumNames<T>.Names;
        var text = value switch
        {
            bool flag => flag ? "1" : "0",
            double number => FloatText(number, names is not null),
            float single => FloatText(single, names is not null),
            decimal precise => FloatText((double)precise, names is not null),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
        };
        if (names is not null) return names.TryGetValue(text, out var named) ? named : null;
        if (value is false) text = "0";
        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var numeric))
            return null;
        var integral = decimal.Truncate(numeric).ToString("0", CultureInfo.InvariantCulture);
        return System.Enum.TryParse<T>(integral, out var parsed) && System.Enum.IsDefined(parsed) ? parsed : null;
    }
    private static string FloatText(double value, bool stringBacked) => stringBacked && value >= long.MinValue && value < 9223372036854775808d
        ? ((long)value).ToString(CultureInfo.InvariantCulture)
        : PhpNumber.FloatText(value);

}
