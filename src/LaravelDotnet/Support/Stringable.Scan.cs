using System.Globalization;
using System.Numerics;
using System.Text;

namespace LaravelDotnet.Support;

public partial class Stringable
{
    public Collection Scan(string format) => new(PhpStringScanner.Scan(value, Utf8.GetBytes(format), false));
    public IReadOnlyList<object?> ScanUtf8(ReadOnlySpan<byte> format) => PhpStringScanner.Scan(value, format, true);
}

// Adapted from PHP 8.4.29 ext/standard/scanf.c, originally derived from Tcl.
// See LICENSE.php.md and LICENSE.tcl.md for copyright and license notices.
// Original LaravelDotnet modifications are licensed under MIT.
internal static class PhpStringScanner
{
    private sealed record Field(byte Literal, bool Space, byte Conversion, bool Suppress, int Index, ulong Width, bool[]? Set);
    private static bool Space(byte value) => value is 9 or 10 or 11 or 12 or 13 or 32;
    private static bool Digit(byte value) => value is >= (byte)'0' and <= (byte)'9';
    private static byte At(ReadOnlySpan<byte> value, int index) => index < value.Length ? value[index] : (byte)0;
    private static ulong Number(ReadOnlySpan<byte> value, ref int index)
    {
        ulong result = 0;
        while (Digit(At(value, index)))
        {
            var digit = (uint)(value[index++] - '0');
            result = result > (ulong.MaxValue - digit) / 10 ? ulong.MaxValue : result * 10 + digit;
        }
        return result;
    }
    private static List<Field> Parse(ReadOnlySpan<byte> format, out int count)
    {
        var fields = new List<Field>();
        var assignments = new HashSet<int>();
        var sequential = false; var positional = false; var next = 0;
        count = 0;
        for (var index = 0; At(format, index) != 0;)
        {
            var ch = format[index++];
            if (ch != '%' || At(format, index) == '%')
            {
                if (ch == '%') index++;
                fields.Add(new(ch, Space(ch), 0, false, 0, 0, null));
                continue;
            }
            var suppress = At(format, index) == '*';
            if (suppress) index++;
            else
            {
                var numberEnd = index;
                var argument = Number(format, ref numberEnd);
                if (numberEnd != index && At(format, numberEnd) == '$')
                {
                    // PHP stores the unsigned argument parser's result in a C int.
                    var position = unchecked((int)argument);
                    if (position is < 1 or > 255) throw new ArgumentException("Argument index out of range.", nameof(format));
                    positional = true; next = position - 1; index = numberEnd + 1;
                }
                else sequential = true;
                if (sequential && positional) throw new ArgumentException("Cannot mix sequential and numbered conversions.", nameof(format));
            }
            var width = Number(format, ref index);
            if (At(format, index) is (byte)'l' or (byte)'L' or (byte)'h') index++;
            var conversion = At(format, index++);
            bool[]? set = null;
            if (conversion == '[') set = ParseSet(format, ref index);
            else if (!"ndDioxXufeEgsc"u8.Contains(conversion)) throw new ArgumentException("Bad scan conversion character.", nameof(format));
            fields.Add(new(0, false, conversion, suppress, next, width, set));
            if (!suppress)
            {
                if (!assignments.Add(next)) throw new ArgumentException("Variable assigned by multiple numbered conversions.", nameof(format));
                count = Math.Max(count, ++next);
            }
        }
        return fields;
    }
    private static bool[] ParseSet(ReadOnlySpan<byte> format, ref int index)
    {
        var invert = At(format, index) == '^';
        if (invert) index++;
        var close = index;
        if (At(format, close) == ']') close++;
        while (At(format, close) != ']' && At(format, close) != 0) close++;
        if (At(format, close) == 0) throw new ArgumentException("Unmatched [ in format string.", nameof(format));
        var set = new bool[256];
        var start = At(format, index);
        if (start is (byte)']' or (byte)'-') set[format[index++]] = true;
        while (index < close)
        {
            var ch = format[index++];
            if (At(format, index) == '-') start = ch;
            else if (ch == '-')
            {
                if (index == close) { set[start] = true; set[ch] = true; }
                else
                {
                    var end = format[index++];
                    var low = Math.Min(unchecked((sbyte)start), unchecked((sbyte)end));
                    var high = Math.Max(unchecked((sbyte)start), unchecked((sbyte)end));
                    for (var b = (int)low; b <= high; b++) set[unchecked((byte)b)] = true;
                }
            }
            else set[ch] = true;
        }
        index = close + 1;
        if (invert) for (var b = 0; b < set.Length; b++) set[b] = !set[b];
        return set;
    }
    internal static object?[] Scan(ReadOnlySpan<byte> input, ReadOnlySpan<byte> format, bool raw)
    {
        var fields = Parse(format, out var count);
        var results = new object?[count];
        var position = 0; var conversions = 0;
        foreach (var field in fields)
        {
            if (field.Space)
            {
                while (Space(At(input, position))) position++;
                continue;
            }
            if (field.Conversion == 0)
            {
                if (At(input, position) == 0) return conversions == 0 ? [] : results;
                if (input[position++] != field.Literal) break;
                continue;
            }
            if (field.Conversion == 'n')
            {
                if (!field.Suppress) results[field.Index] = (long)position;
                conversions++;
                continue;
            }
            if (field.Conversion is not ((byte)'c' or (byte)'['))
                while (Space(At(input, position))) position++;
            if (At(input, position) == 0) return conversions == 0 ? [] : results;
            var start = position;
            object? result;
            if (field.Conversion is (byte)'s' or (byte)'c' or (byte)'[')
            {
                var width = field.Width == 0 ? field.Conversion == 'c' ? 1UL : ulong.MaxValue : field.Width;
                while (At(input, position) != 0 && (ulong)(position - start) < width &&
                    (field.Set is null ? !Space(input[position]) : field.Set[input[position]])) position++;
                if (field.Set is not null && position == start) break;
                var bytes = input[start..position].ToArray();
                result = raw || field.Suppress ? bytes : new UTF8Encoding(false, true).GetString(bytes);
            }
            else
            {
                var width = (int)(field.Width == 0 ? 63 : Math.Min(field.Width, 63));
                var floating = field.Conversion is (byte)'f' or (byte)'e' or (byte)'E' or (byte)'g';
                var valid = floating ? FloatToken(input, ref position, width) : IntegerToken(input, ref position, width, field.Conversion);
                if (!valid) return At(input, position) == 0 && conversions == 0 ? [] : results;
                var token = Encoding.ASCII.GetString(input[start..position]);
                result = floating ? double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture) : Integer(token, field.Conversion);
                if (raw && result is string text) result = Encoding.ASCII.GetBytes(text);
            }
            if (!field.Suppress) results[field.Index] = result;
            conversions++;
        }
        return results;
    }
    private static bool IntegerToken(ReadOnlySpan<byte> input, ref int position, int width, byte conversion)
    {
        var numberBase = conversion switch { (byte)'i' => 0, (byte)'o' => 8, (byte)'x' or (byte)'X' => 16, _ => 10 };
        var start = position;
        var sign = true; var noDigits = true; var noZero = true; var hex = false;
        while (position - start < width && At(input, position) != 0)
        {
            var ch = input[position];
            if (ch == '0')
            {
                if (numberBase == 16) hex = true;
                if (numberBase == 0) { numberBase = 8; hex = true; }
                if (noZero) { sign = false; noDigits = false; noZero = false; }
                else { sign = false; hex = false; noDigits = false; }
            }
            else if (ch is >= (byte)'1' and <= (byte)'9')
            {
                if (numberBase == 0) numberBase = 10;
                if (ch >= '8' && numberBase <= 8) break;
                sign = hex = noDigits = false;
            }
            else if (ch is >= (byte)'a' and <= (byte)'f' or >= (byte)'A' and <= (byte)'F')
            {
                if (numberBase <= 10) break;
                sign = hex = noDigits = false;
            }
            else if (ch is (byte)'+' or (byte)'-') { if (!sign) break; sign = false; }
            else if (ch is (byte)'x' or (byte)'X')
            {
                if (!hex || position != start + 1) break;
                numberBase = 16; hex = false;
            }
            else break;
            position++;
        }
        if (noDigits) return false;
        if (input[position - 1] is (byte)'x' or (byte)'X') position--;
        return true;
    }
    private static bool FloatToken(ReadOnlySpan<byte> input, ref int position, int width)
    {
        var start = position;
        var sign = true; var noDigits = true; var point = true; var exponent = true;
        while (position - start < width && At(input, position) != 0)
        {
            var ch = input[position];
            if (Digit(ch)) { sign = false; noDigits = false; }
            else if (ch is (byte)'+' or (byte)'-') { if (!sign) break; sign = false; }
            else if (ch == '.') { if (!point) break; sign = point = false; }
            else if (ch is (byte)'e' or (byte)'E')
            {
                if (noDigits || !exponent) break;
                exponent = point = false; sign = noDigits = true;
            }
            else break;
            position++;
        }
        if (!noDigits) return true;
        if (exponent) return false;
        position--;
        if (input[position] is not ((byte)'e' or (byte)'E')) position--;
        return true;
    }
    private static object Integer(string token, byte conversion)
    {
        var negative = token[0] == '-';
        var index = token[0] is '+' or '-' ? 1 : 0;
        var numberBase = conversion switch { (byte)'i' => token[index] == '0' ? 8 : 10, (byte)'o' => 8, (byte)'x' or (byte)'X' => 16, _ => 10 };
        if (index + 1 < token.Length && token[index] == '0' && token[index + 1] is 'x' or 'X' && (numberBase == 16 || conversion == 'i')) { numberBase = 16; index += 2; }
        var value = BigInteger.Zero;
        for (; index < token.Length; index++)
        {
            var ch = token[index];
            var digit = ch <= '9' ? ch - '0' : char.ToLowerInvariant(ch) - 'a' + 10;
            if (digit >= numberBase) break;
            value = value * numberBase + digit;
        }
        if (conversion == 'u')
        {
            var overflow = value > ulong.MaxValue;
            value = overflow ? ulong.MaxValue : negative ? (BigInteger.One << 64) - value : value;
            value &= ulong.MaxValue;
            return value > long.MaxValue ? value.ToString(CultureInfo.InvariantCulture) : (object)(long)value;
        }
        if (negative) value = -value;
        return (long)BigInteger.Clamp(value, long.MinValue, long.MaxValue);
    }
}
