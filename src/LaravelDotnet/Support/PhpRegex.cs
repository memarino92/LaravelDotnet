using System.Text;
using PCRE;

namespace LaravelDotnet.Support;

internal static partial class PhpRegex
{
    // php_pcre_split_impl, PHP 8.4.29 (7d70f887545452179c543abf44c97d643498f62d).
    // Copyright (c) 1999-2024 The PHP Group; see LICENSE.php.md.
    internal static IReadOnlyList<ByteStringSplitSegment> Split(string declaration, ReadOnlySpan<byte> value, int limit, StringSplitFlags flags)
    {
        var compiled = Compile(Encoding.UTF8.GetBytes(declaration), out var unicode);
        if (compiled is null) return [];
        var result = new List<ByteStringSplitSegment>();
        var offset = 0;
        var remaining = limit is 0 or -1 ? int.MaxValue : Math.Max(1, limit);
        var noEmpty = flags.HasFlag(StringSplitFlags.NoEmpty);
        try
        {
            if (remaining > 1)
            {
                using var buffer = compiled.CreateMatchBuffer(new PcreMatchSettings { MatchLimit = 1_000_000, DepthLimit = 100_000 });
                var matches = new MatchCursor(value, buffer, unicode);
                while (matches.MoveNext())
                {
                    var match = matches.Current;
                    if (!noEmpty || match.Index > offset)
                    {
                        result.Add(new(value.Slice(offset, match.Index - offset).ToArray(), offset));
                        remaining--;
                    }
                    if (flags.HasFlag(StringSplitFlags.DelimiterCapture))
                    {
                        var lastCapture = match.CaptureCount;
                        while (lastCapture > 0 && !match[lastCapture].Success) lastCapture--;
                        for (var group = 1; group <= lastCapture; group++)
                        {
                            var capture = match[group];
                            if (!noEmpty || capture.Length > 0)
                                result.Add(new(capture.Value.ToArray(), capture.Success ? capture.Index : -1));
                        }
                    }
                    offset = match.EndIndex;
                    if (remaining == 1) break;
                }
            }
            if (!noEmpty || offset < value.Length) result.Add(new(value[offset..].ToArray(), offset));
            return result;
        }
        catch (PcreMatchException) { return []; }
    }

    internal static byte[] Match(string declaration, ReadOnlySpan<byte> value)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        var compiled = Compile(Encoding.UTF8.GetBytes(declaration), out var unicode);
        if (compiled is null) return [];
        try
        {
            using var buffer = compiled.CreateMatchBuffer(new PcreMatchSettings { MatchLimit = 1_000_000, DepthLimit = 100_000 });
            var matches = new MatchCursor(value, buffer, unicode);
            if (!matches.MoveNext()) return [];
            var match = matches.Current;
            var lastCapture = match.CaptureCount;
            while (lastCapture > 0 && !match[lastCapture].Success) lastCapture--;
            return lastCapture > 0 ? match[1].Value.ToArray() : match.Value.ToArray();
        }
        catch (PcreMatchException) { return []; }
    }

    internal static IReadOnlyList<byte[]> MatchAll(string declaration, ReadOnlySpan<byte> value)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        var compiled = Compile(Encoding.UTF8.GetBytes(declaration), out var unicode);
        var result = new List<byte[]>();
        if (compiled is null) return result;
        try
        {
            using var buffer = compiled.CreateMatchBuffer(new PcreMatchSettings { MatchLimit = 1_000_000, DepthLimit = 100_000 });
            var matches = new MatchCursor(value, buffer, unicode);
            while (matches.MoveNext())
            {
                var match = matches.Current;
                result.Add(compiled.PatternInfo.CaptureCount > 0 ? match[1].Value.ToArray() : match.Value.ToArray());
            }
        }
        catch (PcreMatchException) { /* PHP retains columns accumulated before a later matching error. */ }
        return result;
    }

    internal static bool IsMatch(string declaration, ReadOnlySpan<byte> value)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        var compiled = Compile(Encoding.UTF8.GetBytes(declaration), out var unicode);
        if (compiled is null) return false;
        try
        {
            using var buffer = compiled.CreateMatchBuffer(new PcreMatchSettings { MatchLimit = 1_000_000, DepthLimit = 100_000 });
            var matches = new MatchCursor(value, buffer, unicode);
            return matches.MoveNext();
        }
        catch (PcreMatchException) { return false; }
    }

    private ref struct MatchCursor
    {
        private readonly ReadOnlySpan<byte> value;
        private readonly PcreMatchBuffer8Bit buffer;
        private readonly bool unicode;
        private int search;
        private bool anchored;
        private bool validateUtf;
        private bool started;
        private bool finished;
        internal PcreRefMatch8Bit Current { get; private set; }

        internal MatchCursor(ReadOnlySpan<byte> value, PcreMatchBuffer8Bit buffer, bool unicode)
        {
            this.value = value;
            this.buffer = buffer;
            this.unicode = unicode;
            validateUtf = unicode;
        }

        internal bool MoveNext()
        {
            if (finished) return false;
            if (started) { search = Current.EndIndex; anchored = Current.Length == 0; }
            started = true;
            while (search <= value.Length)
            {
                var options = anchored ? PcreMatchOptions.Anchored | PcreMatchOptions.NotEmptyAtStart : PcreMatchOptions.None;
                // PHP's /u modifier controls validation and advancement, independently of inline (*UTF).
                if (!validateUtf) options |= PcreMatchOptions.NoUtfCheck;
                Current = buffer.Match(value, search, options);
                validateUtf = false;
                if (Current.Success) return true;
                if (!anchored || search == value.Length) break;
                search++;
                if (unicode) while (search < value.Length && (value[search] & 0xc0) == 0x80) search++;
                anchored = false;
            }
            finished = true;
            return false;
        }
    }

    internal static PcreRegex8Bit? Compile(ReadOnlySpan<byte> declaration) => Compile(declaration, out _);

    private static PcreRegex8Bit? Compile(ReadOnlySpan<byte> declaration, out bool unicode)
    {
        unicode = false;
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
                case (byte)'u': options |= PcreOptions.Utf | PcreOptions.Ucp | PcreOptions.NeverBackslashC; unicode = true; break;
                case (byte)'r': extra |= PcreExtraCompileOptions.CaselessRestrict; break;
                case (byte)'S' or (byte)'X' or 32 or 10 or 13: break;
                default: return null;
            }
        }
        try
        {
            var settings = new PcreRegexSettings { Options = options, ExtraCompileOptions = extra, NewLine = PcreNewLine.Lf };
            return new PcreRegex8Bit(bytes.Slice(start, end - start), Encoding.UTF8, settings);
        }
        catch (PcrePatternException) { return null; }
    }

}
