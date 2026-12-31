using System.Text;

namespace LaravelDotnet.Support;

public partial class Stringable
{
    public long ToInteger(int @base = 10)
    {
        if (@base == 10) return DataNumber.Integer(Encoding.Latin1.GetString(value), 0, strict: false)!.Value;
        if (@base != 0 && @base is < 2 or > 36) return 0;
        var bytes = value.AsSpan();
        var position = 0;
        while (position < bytes.Length && bytes[position] is 9 or 10 or 11 or 12 or 13 or 32) position++;
        var negative = position < bytes.Length && bytes[position] == '-';
        if (position < bytes.Length && bytes[position] is (byte)'+' or (byte)'-') position++;
        if (@base == 0)
        {
            @base = 10;
            if (position < bytes.Length && bytes[position] == '0')
            {
                @base = 8;
                if (position + 1 < bytes.Length && bytes[position + 1] is (byte)'x' or (byte)'X') @base = 16;
                else if (position + 1 < bytes.Length && bytes[position + 1] is (byte)'b' or (byte)'B') @base = 2;
            }
        }
        if (position + 1 < bytes.Length && bytes[position] == '0' &&
            (@base == 16 && bytes[position + 1] is (byte)'x' or (byte)'X' ||
             @base == 2 && bytes[position + 1] is (byte)'b' or (byte)'B')) position += 2;
        var limit = negative ? 1UL << 63 : (ulong)long.MaxValue;
        ulong magnitude = 0;
        for (; position < bytes.Length; position++)
        {
            var character = bytes[position];
            var digit = character switch
            {
                >= (byte)'0' and <= (byte)'9' => character - '0',
                >= (byte)'a' and <= (byte)'z' => character - 'a' + 10,
                >= (byte)'A' and <= (byte)'Z' => character - 'A' + 10,
                _ => -1
            };
            if (digit < 0 || digit >= @base) break;
            if (magnitude > (limit - (uint)digit) / (uint)@base) return negative ? long.MinValue : long.MaxValue;
            magnitude = magnitude * (uint)@base + (uint)digit;
        }
        if (!negative) return (long)magnitude;
        return magnitude == 1UL << 63 ? long.MinValue : -(long)magnitude;
    }

    public double ToFloat() => DataNumber.Float(Encoding.Latin1.GetString(value), 0, strict: false)!.Value;

    public bool ToBoolean()
    {
        var text = Encoding.Latin1.GetString(value).Trim(' ', '\t', '\r', '\n', '\v');
        return text == "1" || text.Equals("true", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("on", StringComparison.OrdinalIgnoreCase) || text.Equals("yes", StringComparison.OrdinalIgnoreCase);
    }
}
