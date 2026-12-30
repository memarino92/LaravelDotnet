using System.Text;

namespace LaravelDotnet.Support;

internal static class UnicodeCase
{
    internal static bool IsUnchanged(string text, bool upper)
    {
        for (var index = 0; index < text.Length;)
        {
            if (!Rune.TryGetRuneAt(text, index, out var rune)) return false;
            if ((UnicodeTextProperties.Flags(rune.Value) & (upper ? 8 : 4)) != 0) return false;
            index += rune.Utf16SequenceLength;
        }
        return true;
    }
}
