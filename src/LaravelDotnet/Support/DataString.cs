using System.Globalization;

namespace LaravelDotnet.Support;

internal static class DataString
{
    internal static string? Read(object? value, bool strict) => value switch
    {
        string text => text,
        char character => character.ToString(),
        byte or sbyte or short or ushort or int or uint or long or ulong or decimal =>
            Convert.ToString(value, CultureInfo.InvariantCulture),
        double number => PhpNumber.FloatText(number),
        float number => PhpNumber.FloatText(number),
        _ when value is not null && !Arr.Accessible(value) && value is not bool &&
            value.GetType().GetMethod(nameof(ToString), Type.EmptyTypes)?.DeclaringType != typeof(object) => value.ToString(),
        _ when strict => null,
        true => "1",
        false or null => "",
        _ => "Array"
    };
}
