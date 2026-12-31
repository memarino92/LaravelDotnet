using System.Text;
using PCRE;

namespace LaravelDotnet.Support;

internal static class PhpRegex
{
    internal static bool IsMatch(string declaration, ReadOnlySpan<byte> value)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        var compiled = Compile(Encoding.UTF8.GetBytes(declaration));
        if (compiled is null) return false;
        try
        {
            using var match = compiled.CreateMatchBuffer(new PcreMatchSettings { MatchLimit = 1_000_000, DepthLimit = 100_000 });
            return match.IsMatch(value);
        }
        catch (PcreMatchException) { return false; }
    }

    internal static PcreRegex8Bit? Compile(ReadOnlySpan<byte> declaration)
    {
        var bytes = declaration;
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
        foreach (var modifier in bytes[(end + 1)..])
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
        try { return new PcreRegex8Bit(bytes.Slice(start, end - start), Encoding.UTF8, new PcreRegexSettings { Options = options, ExtraCompileOptions = extra }); }
        catch (PcrePatternException) { return null; }
    }

}
