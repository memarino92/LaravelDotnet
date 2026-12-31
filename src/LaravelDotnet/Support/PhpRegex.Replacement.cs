using System.Globalization;
using PCRE;

namespace LaravelDotnet.Support;

internal static partial class PhpRegex
{
    internal static byte[]? Replace(string declaration, ReadOnlySpan<byte> subject, ReadOnlySpan<byte> replacement,
        Func<IReadOnlyDictionary<string, byte[]>, object?>? callback, int limit)
    {
        var compiled = Compile(System.Text.Encoding.UTF8.GetBytes(declaration), out var unicode);
        if (compiled is null) return null;
        if (limit == 0) return subject.ToArray();
        using var output = new MemoryStream();
        using var buffer = compiled.CreateMatchBuffer(new PcreMatchSettings { MatchLimit = 1_000_000, DepthLimit = 100_000 });
        var matches = new MatchCursor(subject, buffer, unicode);
        var remaining = limit < 0 ? int.MaxValue : limit;
        var offset = 0;
        var names = new Dictionary<int, string>();
        if (callback is not null)
            foreach (var name in compiled.PatternInfo.GroupNames)
                foreach (var index in compiled.PatternInfo.GetGroupIndexesByName(name)) names[index] = name;
        while (remaining > 0)
        {
            bool found;
            try { found = matches.MoveNext(); }
            catch (PcreMatchException) { return null; }
            if (!found) break;
            var match = matches.Current;
            output.Write(subject.Slice(offset, match.Index - offset));
            if (callback is null) AppendReplacement(output, replacement, match);
            else
            {
                var lastCapture = match.CaptureCount;
                while (lastCapture > 0 && !match[lastCapture].Success) lastCapture--;
                var captures = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                for (var index = 0; index <= lastCapture; index++)
                {
                    var capture = match[index];
                    if (names.TryGetValue(index, out var name) && (capture.Success || !captures.ContainsKey(name)))
                        captures[name] = capture.Value.ToArray();
                    captures[index.ToString(CultureInfo.InvariantCulture)] = capture.Value.ToArray();
                }
                output.Write(Str.RegexValueBytes(callback(captures)));
            }
            offset = match.EndIndex;
            remaining--;
        }
        output.Write(subject[offset..]);
        return output.ToArray();
    }

    private static void AppendReplacement(Stream output, ReadOnlySpan<byte> replacement, PcreRefMatch8Bit match)
    {
        for (var index = 0; index < replacement.Length; index++)
        {
            var character = replacement[index];
            if (character is (byte)'$' or (byte)'\\' && index + 1 < replacement.Length)
            {
                var next = index + 1;
                var braced = character == '$' && replacement[next] == '{';
                if (braced) next++;
                if (next < replacement.Length && replacement[next] is >= (byte)'0' and <= (byte)'9')
                {
                    var group = replacement[next++] - '0';
                    if (next < replacement.Length && replacement[next] is >= (byte)'0' and <= (byte)'9')
                        group = group * 10 + replacement[next++] - '0';
                    if (!braced || next < replacement.Length && replacement[next] == '}')
                    {
                        if (group <= match.CaptureCount) output.Write(match[group].Value);
                        index = braced ? next : next - 1;
                        continue;
                    }
                }
                if (character == '\\' && replacement[index + 1] is (byte)'\\' or (byte)'$')
                {
                    output.WriteByte(replacement[++index]);
                    continue;
                }
            }
            output.WriteByte(character);
        }
    }
}
