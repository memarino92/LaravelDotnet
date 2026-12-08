namespace LaravelDotnet.Support;

public enum CollectionSortMode { Regular, String, Natural }

internal static class CollectionOrdering
{
    internal static IComparer<object?> ComparerFor(CollectionSortMode mode) => mode switch
    {
        CollectionSortMode.Regular => Comparer<object?>.Create(Arr.CompareValues),
        CollectionSortMode.String => Comparer<object?>.Create((a, b) => string.CompareOrdinal(Text(a), Text(b))),
        CollectionSortMode.Natural => Comparer<object?>.Create((a, b) => CompareNatural(Text(a), Text(b))),
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    private static string Text(object? value) => DataString.Read(value, strict: false) ?? "";

    private static int CompareNatural(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        while (left.Length > 1 && left[0] == '0' && char.IsAsciiDigit(left[1])) left = left[1..];
        while (right.Length > 1 && right[0] == '0' && char.IsAsciiDigit(right[1])) right = right[1..];
        while (!left.IsEmpty && !right.IsEmpty)
        {
            left = left.TrimStart(" \t\n\r\v\f");
            right = right.TrimStart(" \t\n\r\v\f");
            if (left.IsEmpty || right.IsEmpty) break;
            if (char.IsAsciiDigit(left[0]) && char.IsAsciiDigit(right[0]))
            {
                var a = Digits(left);
                var b = Digits(right);
                if (a[0] != '0' && b[0] != '0' && a.Length != b.Length) return a.Length.CompareTo(b.Length);
                var order = a.SequenceCompareTo(b);
                if (order != 0) return order;
                left = left[a.Length..];
                right = right[b.Length..];
                continue;
            }
            if (left[0] != right[0]) return left[0].CompareTo(right[0]);
            left = left[1..];
            right = right[1..];
        }
        return left.Length.CompareTo(right.Length);
    }

    private static ReadOnlySpan<char> Digits(ReadOnlySpan<char> text)
    {
        var length = 1;
        while (length < text.Length && char.IsAsciiDigit(text[length])) length++;
        return text[..length];
    }
}
