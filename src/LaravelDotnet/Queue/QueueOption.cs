using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

internal static class QueueOption
{
    internal static string? Optional(object? value) => value is null ? null : Required(value);
    internal static string Required(object value) => value switch
    {
        null => throw new ArgumentNullException(nameof(value)),
        string text => text,
        Enum option => EnumNames.Key(option),
        Stringable text => text.ToString(),
        bool flag => flag ? "1" : "",
        double number => PhpNumber.FloatText(number),
        float number => PhpNumber.FloatText(number),
        byte or sbyte or short or ushort or int or uint or long or ulong or decimal => Convert.ToString(value, CultureInfo.InvariantCulture)!,
        _ => throw new ArgumentException("Queue and connection names must be strings, enums, or scalar values.", nameof(value)),
    };
}
