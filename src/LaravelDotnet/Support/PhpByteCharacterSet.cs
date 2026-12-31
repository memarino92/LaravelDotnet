namespace LaravelDotnet.Support;

internal static class PhpByteCharacterSet
{
    // PHP 8.4.29 php_charmask; see LICENSE.php.md for upstream terms.
    internal static void Fill(ReadOnlySpan<byte> characters, Span<bool> mask, bool rejectMalformed = true)
    {
        mask.Clear();
        for (var index = 0; index < characters.Length; index++)
        {
            var value = characters[index];
            if (characters.Length - index >= 4 && characters[index + 1] == '.' && characters[index + 2] == '.' && characters[index + 3] >= value)
            {
                var last = characters[index + 3];
                for (var code = (int)value; code <= last; code++) mask[code] = true;
                index += 3;
            }
            else if (value == '.' && index + 1 < characters.Length && characters[index + 1] == '.')
            {
                if (rejectMalformed) throw new ArgumentException("Character ranges must have an increasing byte on each side of '..'.", nameof(characters));
            }
            else mask[value] = true;
        }
    }
}
