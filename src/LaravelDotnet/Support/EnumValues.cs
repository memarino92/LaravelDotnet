using System.Globalization;

namespace LaravelDotnet.Support;

internal static class EnumValues<T> where T : struct, Enum
{
    public static T? Read(object? value)
    {
        if (value is null || Arr.Accessible(value)) return null;
        var text = value switch
        {
            bool flag => flag ? "1" : "",
            double number => PhpNumber.FloatText(number),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
        };
        if (EnumNames<T>.Names is { } names) return names.TryGetValue(text, out var named) ? named : null;
        if (value is false) text = "0";
        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var numeric))
            return null;
        var integral = decimal.Truncate(numeric).ToString("0", CultureInfo.InvariantCulture);
        return System.Enum.TryParse<T>(integral, out var parsed) && System.Enum.IsDefined(parsed) ? parsed : null;
    }
}
