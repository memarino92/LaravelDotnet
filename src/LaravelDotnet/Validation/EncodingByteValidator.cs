using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Validation;

// Byte-language tables are factual membership results from the pinned mbstring reference.
internal sealed partial class EncodingByteValidator
{
    private sealed record Mode(bool End, byte[] Single, byte[] Pairs, int[] Transitions);
    private sealed record Table(string Kind, byte[] Single, byte[]? Pairs, byte[]? Triples, byte[]? Quads, int[][]? QuadRanges,
        byte[]? ShiftedSingle, byte[]? ShiftedPairs, byte[][]? Commands, Mode[]? Modes);
    private static readonly Lazy<Dictionary<string, EncodingByteValidator>> Validators = new(Load);
    private readonly string name;
    private readonly Table table;
    private EncodingByteValidator(string name, Table table) { this.name = name; this.table = table; }
    internal static IEnumerable<string> ImplementedNames => Validators.Value.Values.Select(value => value.name);
    internal static EncodingByteValidator Create(string name)
    {
        if (Validators.Value.TryGetValue(FilePolicy.AsciiLower(name), out var validator)) return validator;
        // Laravel's Unicode name check can succeed before mbstring rejects a non-ASCII spelling.
        if (Validators.Value.ContainsKey(name.ToLowerInvariant()))
            throw new ArgumentException($"mb_check_encoding(): Argument #2 ($encoding) must be a valid encoding, \"{name}\" given");
        throw new ArgumentException($"Validation rule encoding parameter [{name}] is not a valid encoding.");
    }

    internal bool Check(ReadOnlySpan<byte> bytes)
    {
        switch (table.Kind)
        {
            case "utf8":
                while (!bytes.IsEmpty)
                {
                    if (Rune.DecodeFromUtf8(bytes, out _, out var consumed) != OperationStatus.Done) return false;
                    bytes = bytes[consumed..];
                }
                return true;
            case "ucs2": return bytes.Length % 2 == 0;
            case "ucs4":
                if (bytes.Length % 4 != 0) return false;
                for (var i = 0; i < bytes.Length; i += 4) if (BinaryPrimitives.ReadUInt32BigEndian(bytes[i..]) == uint.MaxValue) return false;
                return true;
            case "utf16": return CheckUtf16(bytes);
            case "utf32": return CheckUtf32(bytes);
            case "utf7" or "utf7imap": return CheckUtf7(bytes);
            case "hz": return CheckHz(bytes);
            case "modes": return CheckModes(bytes);
        }
        var offset = 0;
        while (offset < bytes.Length)
        {
            var first = bytes[offset];
            if (Bit(table.Single, first)) { offset++; continue; }
            if (offset + 1 >= bytes.Length) return false;
            var second = bytes[offset + 1];
            if (table.Pairs is not null && Bit(table.Pairs, first * 256 + second)) { offset += 2; continue; }
            if (table.Kind == "eucJp" && first == 0x8f && offset + 2 < bytes.Length && Bit(table.Triples!, second * 256 + bytes[offset + 2])) { offset += 3; continue; }
            if (table.Kind == "eucTw" && first == 0x8e && second is >= 0xa1 and <= 0xb0 && offset + 3 < bytes.Length &&
                bytes[offset + 2] is >= 0xa1 and <= 0xfe && bytes[offset + 3] is >= 0xa1 and <= 0xfe &&
                Bit(table.Quads!, ((second - 0xa1) * 94 + bytes[offset + 2] - 0xa1) * 94 + bytes[offset + 3] - 0xa1)) { offset += 4; continue; }
            if (table.Kind == "gb18030" && first is >= 0x81 and <= 0xfe && second is >= 0x30 and <= 0x39 && offset + 3 < bytes.Length &&
                bytes[offset + 2] is >= 0x81 and <= 0xfe && bytes[offset + 3] is >= 0x30 and <= 0x39)
            {
                var index = ((first - 0x81) * 10 + second - 0x30) * 1260 + (bytes[offset + 2] - 0x81) * 10 + bytes[offset + 3] - 0x30;
                if (InRanges(table.QuadRanges!, index)) { offset += 4; continue; }
            }
            return false;
        }
        return true;
    }

    private bool CheckUtf16(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length % 2 != 0) return false;
        var little = name.EndsWith("LE", StringComparison.Ordinal);
        if (name == "UTF-16" && bytes.Length >= 2)
        {
            if (BinaryPrimitives.ReadUInt16BigEndian(bytes) == 0xfffe) { little = true; bytes = bytes[2..]; }
            else if (BinaryPrimitives.ReadUInt16BigEndian(bytes) == 0xfeff) bytes = bytes[2..];
        }
        while (!bytes.IsEmpty)
        {
            var point = little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);
            bytes = bytes[2..];
            if (point is >= 0xdc00 and <= 0xdfff) return false;
            if (point is < 0xd800 or > 0xdbff) continue;
            if (bytes.Length < 2) return false;
            var low = little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);
            if (low is < 0xdc00 or > 0xdfff) return false;
            bytes = bytes[2..];
        }
        return true;
    }
    private bool CheckUtf32(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length % 4 != 0) return false;
        var little = name.EndsWith("LE", StringComparison.Ordinal);
        if (name == "UTF-32" && bytes.Length >= 4)
        {
            if (BinaryPrimitives.ReadUInt32BigEndian(bytes) == 0xfffe0000) { little = true; bytes = bytes[4..]; }
            else if (BinaryPrimitives.ReadUInt32BigEndian(bytes) == 0xfeff) bytes = bytes[4..];
        }
        for (var i = 0; i < bytes.Length; i += 4)
        {
            var point = little ? BinaryPrimitives.ReadUInt32LittleEndian(bytes[i..]) : BinaryPrimitives.ReadUInt32BigEndian(bytes[i..]);
            if (point > 0x10ffff || point is >= 0xd800 and <= 0xdfff) return false;
        }
        return true;
    }
    private static bool Bit(byte[] bitmap, int index) => (bitmap[index >> 3] & (1 << (index & 7))) != 0;
    private static bool InRanges(int[][] ranges, int index)
    {
        foreach (var range in ranges) if (index >= range[0] && index < range[1]) return true;
        return false;
    }
    private static Dictionary<string, EncodingByteValidator> Load()
    {
        using var source = typeof(EncodingByteValidator).Assembly.GetManifestResourceStream("LaravelDotnet.Validation.EncodingByteValidity")!;
        using var json = JsonDocument.Parse(source);
        var result = new Dictionary<string, EncodingByteValidator>(StringComparer.Ordinal);
        foreach (var property in json.RootElement.EnumerateObject())
        {
            var row = property.Value;
            byte[]? Optional(string key) => row.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetBytesFromBase64() : null;
            var ranges = row.TryGetProperty("quadRanges", out var value) ? value.Deserialize<int[][]>() : null;
            var commands = row.TryGetProperty("commands", out value) ? value.EnumerateArray().Select(item => item.GetBytesFromBase64()).ToArray() : null;
            var modes = row.TryGetProperty("modes", out value) ? value.EnumerateArray().Select(item => new Mode(item.GetProperty("end").GetBoolean(),
                item.GetProperty("single").GetBytesFromBase64(), item.GetProperty("pairs").GetBytesFromBase64(), item.GetProperty("transitions").Deserialize<int[]>()!)).ToArray() : null;
            var table = new Table(row.GetProperty("kind").GetString()!, row.GetProperty("single").GetBytesFromBase64(), Optional("pairs"), Optional("triples"), Optional("quads"), ranges,
                Optional("shiftedSingle"), Optional("shiftedPairs"), commands, modes);
            result.Add(FilePolicy.AsciiLower(property.Name), new EncodingByteValidator(property.Name, table));
        }
        return result;
    }
}
