namespace LaravelDotnet.Validation;

internal sealed partial class EncodingByteValidator
{
    private bool CheckHz(ReadOnlySpan<byte> bytes)
    {
        var shifted = false;
        var offset = 0;
        while (offset < bytes.Length)
        {
            var first = bytes[offset++];
            if (first == '~')
            {
                // mbstring permits an incomplete trailing tilde, including in the shifted mode.
                if (offset == bytes.Length) return true;
                var escape = bytes[offset++];
                if (escape == '\n') continue;
                if (escape == '{' && !shifted) { shifted = true; continue; }
                if (escape == '}' && shifted) { shifted = false; continue; }
                if (escape == '~' && !shifted) continue;
                return false;
            }
            if (!shifted) { if (!Bit(table.Single, first)) return false; continue; }
            if (Bit(table.ShiftedSingle!, first)) continue;
            if (offset == bytes.Length || !Bit(table.ShiftedPairs!, first * 256 + bytes[offset++])) return false;
        }
        return true;
    }
}
