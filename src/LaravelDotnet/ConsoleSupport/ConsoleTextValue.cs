using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

internal static class ConsoleTextValue
{
    internal static string? Read(object? value, string error, string? parameterName = null)
    {
        if(value is null) return null;
        if(value is string or char or bool or byte or sbyte or short or ushort or int or uint or long or ulong or decimal or double or float) return DataString.Read(value, strict: false);
        var declaring = value.GetType().GetMethod(nameof(object.ToString), Type.EmptyTypes)?.DeclaringType;
        if(declaring is null || declaring == typeof(object) || declaring == typeof(ValueType)) throw new ArgumentException(error, parameterName);
        return value.ToString();
    }
}
