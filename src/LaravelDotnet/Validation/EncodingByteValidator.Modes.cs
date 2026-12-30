namespace LaravelDotnet.Validation;

internal sealed partial class EncodingByteValidator
{
    private bool CheckModes(ReadOnlySpan<byte> bytes)
    {
        var mode = 0;
        var offset = 0;
        while (offset < bytes.Length)
        {
            var first = bytes[offset];
            if (first is 0x0e or 0x0f or 0x1b)
            {
                var command = -1;
                for (var i = 0; i < table.Commands!.Length; i++)
                    if (bytes[offset..].StartsWith(table.Commands[i])) { command = i; break; }
                if (command < 0) return false;
                mode = table.Modes![mode].Transitions[command];
                if (mode < 0) return false;
                offset += table.Commands[command].Length;
                continue;
            }
            var current = table.Modes![mode];
            if (Bit(current.Single, first)) { offset++; continue; }
            if (offset + 1 >= bytes.Length || !Bit(current.Pairs, first * 256 + bytes[offset + 1])) return false;
            offset += 2;
        }
        return table.Modes![mode].End;
    }
}
