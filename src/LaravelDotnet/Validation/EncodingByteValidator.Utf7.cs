namespace LaravelDotnet.Validation;

internal sealed partial class EncodingByteValidator
{
    private bool CheckUtf7(ReadOnlySpan<byte> bytes)
    {
        var imap = table.Kind == "utf7imap";
        var marker = imap ? (byte)'&' : (byte)'+';
        var offset = 0;
        while (offset < bytes.Length)
        {
            var value = bytes[offset++];
            if (value != marker) { if (!Bit(table.Single, value)) return false; continue; }
            if (offset == bytes.Length) return !imap;
            if (bytes[offset] == '-') { offset++; continue; }
            uint buffer = 0;
            var bits = 0;
            var units = 0;
            var highSurrogate = false;
            while (offset < bytes.Length)
            {
                var code = Sextet(bytes[offset], imap);
                if (code < 0) break;
                offset++;
                buffer = (buffer << 6) | (uint)code;
                bits += 6;
                if (bits < 16) continue;
                bits -= 16;
                var point = buffer >> bits;
                buffer &= (1u << bits) - 1;
                if (highSurrogate)
                {
                    if (point is < 0xdc00 or > 0xdfff) return false;
                    highSurrogate = false;
                }
                else if (point is >= 0xdc00 and <= 0xdfff) return false;
                else if (point is >= 0xd800 and <= 0xdbff) highSurrogate = true;
                if (imap && point is >= 0x20 and <= 0x7e && point != '&') return false;
                units++;
            }
            if (units == 0 || bits >= 6 || buffer != 0 || highSurrogate) return false;
            if (offset < bytes.Length && bytes[offset] == '-') offset++;
            else if (imap) return false;
        }
        return true;
    }
    private static int Sextet(byte value, bool imap) => value switch
    {
        >= (byte)'A' and <= (byte)'Z' => value - 'A',
        >= (byte)'a' and <= (byte)'z' => value - 'a' + 26,
        >= (byte)'0' and <= (byte)'9' => value - '0' + 52,
        (byte)'+' => 62,
        (byte)'/' when !imap => 63,
        (byte)',' when imap => 63,
        _ => -1
    };
}
