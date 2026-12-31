using System.Buffers;
using System.Collections.Frozen;
using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Support;

internal static class UnicodeSimpleCaseFold
{
    private static readonly FrozenDictionary<int, int> Mappings = Load();
    internal static int CanonicalScalar(int code) => Mappings.GetValueOrDefault(code, code);
    internal static bool TryFold(string text, out string folded)
    {
        var result = new StringBuilder(text.Length);
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != OperationStatus.Done)
            { folded = ""; return false; }
            result.Append(new Rune(CanonicalScalar(rune.Value)).ToString());
            remaining = remaining[consumed..];
        }
        folded = result.ToString(); return true;
    }
    internal static bool MatchesFolded(string folded, string candidate) => candidate == folded
        || candidate.EndsWith('\n') && candidate.AsSpan(0, candidate.Length - 1).SequenceEqual(folded);
    internal static bool MatchesFoldedLiteral(string folded, string subject) => TryFold(subject, out var candidate) && MatchesFolded(folded, candidate);
    private static FrozenDictionary<int, int> Load()
    {
        using var stream = typeof(UnicodeSimpleCaseFold).Assembly.GetManifestResourceStream("LaravelDotnet.Support.DistinctCaseFold")
            ?? throw new InvalidOperationException("Pinned Unicode case-fold metadata is missing.");
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.GetProperty("mappings").EnumerateArray().ToFrozenDictionary(pair => pair[0].GetInt32(), pair => pair[1].GetInt32());
    }
}
