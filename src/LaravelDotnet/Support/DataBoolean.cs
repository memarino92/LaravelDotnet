namespace LaravelDotnet.Support;

internal static class DataBoolean
{
    internal static bool? Read(object? value)
    {
        return value switch
        {
            bool flag => flag,
            string text => PhpNumber.TrimFilter(text).ToLowerInvariant() switch
            {
                "1" or "true" or "on" or "yes" => true,
                "" or "0" or "false" or "off" or "no" => false,
                _ => null
            },
            double number => Read(PhpNumber.FloatText(number)),
            float number => Read(PhpNumber.FloatText(number)),
            decimal number => number switch { 0 => false, 1 => true, _ => null },
            byte or sbyte or short or ushort or int or uint or long or ulong =>
                Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture) switch { 0 => false, 1 => true, _ => null },
            _ => null
        };
    }
}
