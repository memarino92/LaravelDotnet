using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using PCRE;

namespace LaravelDotnet.Validation;

/// <summary>PHP-delimited patterns evaluated with the 8-bit PCRE2 engine.</summary>
internal sealed class NativeRegexRule
{
    private readonly string name;
    private readonly bool missingPattern;
    private readonly Lazy<PcreRegex8Bit?> pattern;

    internal NativeRegexRule(string name, string? declaration)
    {
        this.name = name;
        missingPattern = declaration is null;
        pattern = new Lazy<PcreRegex8Bit?>(() => Compile(declaration ?? ""));
    }

    internal bool Passes(object? value)
    {
        if (value is JsonElement json) value = JsonData.ConvertJson(json);
        var text = value switch
        {
            string source => source,
            float single => PhpNumber.FloatText(single),
            double number => PhpNumber.FloatText(number),
            decimal number => PhpNumber.FloatText((double)number),
            byte or sbyte or short or ushort or int or uint or long or ulong => Convert.ToString(value, CultureInfo.InvariantCulture),
            _ => null
        };
        if (text is null) return false;
        if (missingPattern) throw new ArgumentException($"Validation rule {name} requires at least 1 parameters.");
        if (pattern.Value is not { } compiled) return false;
        try
        {
            using var match = compiled.CreateMatchBuffer(new PcreMatchSettings { MatchLimit = 1_000_000, DepthLimit = 100_000 });
            return match.IsMatch(Bytes(text)) != (name == "not_regex");
        }
        catch (PcreMatchException) { return false; }
    }

    private static PcreRegex8Bit? Compile(string declaration)
    {
        var bytes = Bytes(declaration);
        var start = 0;
        while (start < bytes.Length && bytes[start] is 32 or 9 or 10 or 11 or 12 or 13) start++;
        if (start == bytes.Length) return null;
        var opening = bytes[start++];
        if (opening is 0 or 92 || opening is >= 48 and <= 57 or >= 65 and <= 90 or >= 97 and <= 122) return null;
        var closing = opening switch { (byte)'(' => (byte)')', (byte)'[' => (byte)']', (byte)'{' => (byte)'}', (byte)'<' => (byte)'>', _ => opening };
        var end = start;
        var depth = 1;
        for (; end < bytes.Length; end++)
        {
            if (bytes[end] == '\\' && end + 1 < bytes.Length) { end++; continue; }
            if (bytes[end] == closing && --depth == 0) break;
            if (opening != closing && bytes[end] == opening) depth++;
        }
        if (end == bytes.Length) return null;
        var options = PcreOptions.Compiled;
        var extra = PcreExtraCompileOptions.None;
        foreach (var modifier in bytes.AsSpan(end + 1))
        {
            switch (modifier)
            {
                case (byte)'i': options |= PcreOptions.Caseless; break;
                case (byte)'m': options |= PcreOptions.MultiLine; break;
                case (byte)'n': options |= PcreOptions.NoAutoCapture; break;
                case (byte)'s': options |= PcreOptions.DotAll; break;
                case (byte)'x': options |= PcreOptions.Extended; break;
                case (byte)'A': options |= PcreOptions.Anchored; break;
                case (byte)'D': options |= PcreOptions.DollarEndOnly; break;
                case (byte)'U': options |= PcreOptions.Ungreedy; break;
                case (byte)'J': options |= PcreOptions.DupNames; break;
                case (byte)'u': options |= PcreOptions.Utf | PcreOptions.Ucp | PcreOptions.NeverBackslashC; break;
                case (byte)'r': extra |= PcreExtraCompileOptions.CaselessRestrict; break;
                case (byte)'S' or (byte)'X' or 32 or 10 or 13: break;
                default: return null;
            }
        }
        try { return new PcreRegex8Bit(bytes.AsSpan(start, end - start), Encoding.UTF8, new PcreRegexSettings { Options = options, ExtraCompileOptions = extra }); }
        catch (PcrePatternException) { return null; }
    }

    // Fixture byte escapes preserve malformed PHP strings. Ordinary .NET strings encode as UTF-8.
    private static byte[] Bytes(string text)
    {
        var result = new ArrayBufferWriter<byte>();
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            var status = Rune.DecodeFromUtf16(remaining, out var rune, out var consumed);
            if (status != OperationStatus.Done && remaining[0] is >= '\udc80' and <= '\udcff')
            {
                result.GetSpan(1)[0] = (byte)(remaining[0] - 0xdc00);
                result.Advance(1);
            }
            else result.Advance(rune.EncodeToUtf8(result.GetSpan(4)));
            remaining = remaining[Math.Max(consumed, 1)..];
        }
        return result.WrittenSpan.ToArray();
    }
}
