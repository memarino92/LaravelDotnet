using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private static bool IsMultipleOf(JsonElement value, string divisor)
        => TextOrNumber(value) is { } text && IsMultipleOfText(text, divisor);
    internal static string? NativeMultipleOfError(object? value, string[] parameters)
    {
        if (parameters.Length == 0) throw new ArgumentException("Validation rule multiple_of requires at least 1 parameters.");
        return NativeNumeric(value) && NativeNumeric(parameters[0]) && IsMultipleOfText(NativeNumberText(value), parameters[0])
            ? null : "The :attribute field must be a multiple of :value.";
    }
    private static bool IsMultipleOfText(string text, string divisor)
    {
        if (DecimalSize.Parse(text) is not { } numerator ||
            DecimalSize.Parse(divisor, constrainExponent: false) is not { } denominator || denominator.Sign == 0)
            return false;
        if (numerator.Sign == 0) return true;

        // Digits have no trailing zeroes. A negative scale difference cannot yield an integer.
        var scale = numerator.Order - numerator.Digits.Length - denominator.Order + denominator.Digits.Length;
        if (scale < 0) return false;
        var dividend = BigInteger.Parse(numerator.Digits, CultureInfo.InvariantCulture);
        var modulus = BigInteger.Parse(denominator.Digits, CultureInfo.InvariantCulture);
        // Keep huge divisor exponents compact rather than allocating billions of zeroes.
        return dividend % modulus * BigInteger.ModPow(10, scale, modulus) % modulus == 0;
    }
}
