using System.Text;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string WordWrap(string value, int characters = 75, string lineBreak = "\n", bool cutLongWords = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(lineBreak);
        if (value.Length == 0) return value;
        if (lineBreak.Length == 0) throw new ArgumentException("The line break must not be empty.", nameof(lineBreak));
        if (characters == 0 && cutLongWords) throw new ArgumentException("Long words cannot be cut at a zero width.", nameof(cutLongWords));
        if (IsAscii(value)) return WrapAsciiSkeleton(value, characters, lineBreak, cutLongWords);
        var skeleton = new StringBuilder(value.Length);
        var replaced = new List<string>();
        var offset = 0;
        var zeroRun = 0;
        var longestZeroRun = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (rune.Value >= 128 || rune.Value == 0x1a)
            {
                skeleton.Append('\u001a');
                replaced.Add(value.Substring(offset, rune.Utf16SequenceLength));
            }
            else skeleton.Append((char)rune.Value);
            zeroRun = rune.Value == 0 ? zeroRun + 1 : 0;
            longestZeroRun = Math.Max(longestZeroRun, zeroRun);
            offset += rune.Utf16SequenceLength;
        }
        var token = new string('\0', checked(longestZeroRun + 1));
        var wrapped = WrapAsciiSkeleton(skeleton.ToString(), characters, token, cutLongWords);
        var restored = new StringBuilder(wrapped.Length);
        var replacementIndex = 0;
        var first = true;
        foreach (var segment in wrapped.Split(token, StringSplitOptions.None))
        {
            if (!first) restored.Append(lineBreak);
            first = false;
            foreach (var character in segment)
                if (character == '\u001a') restored.Append(replaced[replacementIndex++]);
                else restored.Append(character);
        }
        return restored.ToString();
    }

    private static string WrapAsciiSkeleton(string value, int characters, string lineBreak, bool cutLongWords)
    {
        var output = new StringBuilder(value.Length);
        var lineStart = 0;
        var lastSpace = 0;
        var zeroIndex = lineBreak.IndexOf('\0');
        var comparableLength = zeroIndex < 0 ? lineBreak.Length : zeroIndex + 1;
        void AppendSegment(int start, int end) => output.Append(value.AsSpan(start, end - start));
        for (var position = 0; position < value.Length; position++)
        {
            // Native wordwrap compares existing break prefixes through the first NUL.
            if (value.Length - position >= lineBreak.Length && value.AsSpan(position, comparableLength).SequenceEqual(lineBreak.AsSpan(0, comparableLength)))
            {
                AppendSegment(lineStart, position + lineBreak.Length);
                position += lineBreak.Length - 1;
                lineStart = lastSpace = position + 1;
            }
            else if (value[position] == ' ')
            {
                if (position - lineStart >= characters)
                {
                    AppendSegment(lineStart, position);
                    output.Append(lineBreak);
                    lineStart = position + 1;
                }
                lastSpace = position;
            }
            else if (position - lineStart >= characters)
            {
                if (cutLongWords && lineStart >= lastSpace)
                {
                    AppendSegment(lineStart, position);
                    output.Append(lineBreak);
                    lineStart = lastSpace = position;
                }
                else if (lineStart < lastSpace)
                {
                    AppendSegment(lineStart, lastSpace);
                    output.Append(lineBreak);
                    lineStart = lastSpace = lastSpace + 1;
                }
            }
        }
        AppendSegment(lineStart, value.Length);
        return output.ToString();
    }
}
