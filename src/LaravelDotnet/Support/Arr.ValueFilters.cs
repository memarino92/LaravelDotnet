using System.Globalization;

namespace LaravelDotnet.Support;

public static partial class Arr
{
    public static Dictionary<string, object?> OnlyValues(object items, object? values, bool strict = false) =>
        FilterValues(items, values, strict, include: true);

    public static Dictionary<string, object?> ExceptValues(object items, object? values, bool strict = false) =>
        FilterValues(items, values, strict, include: false);

    private static Dictionary<string, object?> FilterValues(object items, object? values, bool strict, bool include)
    {
        var candidates = Wrap(values).Values;
        return Where(items, (value, _) => candidates.Any(candidate => ValuesEqual(value, candidate, strict)) == include);
    }

    internal static bool Integral(object? value) => value is sbyte or byte or short or ushort or int or uint or long or ulong;
    private static bool Floating(object? value) => value is float or double or decimal;

    internal static bool Truthy(object? value) => value switch
    {
        null or false or "" or "0" => false,
        _ when Integral(value) || Floating(value) => Convert.ToDouble(value, CultureInfo.InvariantCulture) != 0,
        _ when Accessible(value) => EntryCount(value) != 0,
        _ => true
    };

    internal static bool ValuesEqual(object? left, object? right, bool strict)
    {
        if (!strict && (left is bool || right is bool)) return Truthy(left) == Truthy(right);
        if (left is null || right is null)
        {
            var other = left ?? right;
            return other is null || (!strict && (other is string text ? text.Length == 0 : !Truthy(other)));
        }
        if (Accessible(left) || Accessible(right))
        {
            if (!Accessible(left) || !Accessible(right) || EntryCount(left) != EntryCount(right)) return false;
            if (strict && !Entries(left).Select(x => x.Key).SequenceEqual(Entries(right).Select(x => x.Key))) return false;
            return Entries(left).All(entry => TryKey(right, entry.Key, out var value) && ValuesEqual(entry.Value, value, strict));
        }
        if (Integral(left) && Integral(right)) return Convert.ToDecimal(left) == Convert.ToDecimal(right);
        if (Floating(left) && Floating(right)) return Convert.ToDouble(left) == Convert.ToDouble(right);
        if (!strict && NumericText(left, out var a) && NumericText(right, out var b))
        {
            if (long.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) &&
                long.TryParse(b, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y)) return x == y;
            var first = double.Parse(a, CultureInfo.InvariantCulture);
            var second = double.Parse(b, CultureInfo.InvariantCulture);
            if (left is string && right is string && first == second
                && (!double.IsFinite(first) || (!a.Contains('.') && !a.Contains('e', StringComparison.OrdinalIgnoreCase)
                    && !b.Contains('.') && !b.Contains('e', StringComparison.OrdinalIgnoreCase))))
                return Equals(left, right);
            return first == second;
        }
        return Equals(left, right);
    }

    private static bool NumericText(object value, out string text)
    {
        text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (Integral(value) || Floating(value)) return true;
        if (value is not string) return false;
        text = text.TrimEnd(' ', '\t', '\r', '\n', '\v', '\f');
        return text.Length != 0 && PhpNumber.NumericPrefix().Match(text).Length == text.Length;
    }

    internal static int CompareKeys(string left, string right)
    {
        if (!NumericText(left, out var a) || !NumericText(right, out var b))
            return string.CompareOrdinal(left, right);
        if (long.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) &&
            long.TryParse(b, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y))
            return x.CompareTo(y);
        return double.Parse(a, CultureInfo.InvariantCulture).CompareTo(double.Parse(b, CultureInfo.InvariantCulture));
    }

    internal static int CompareValues(object? left, object? right)
    {
        if (ReferenceEquals(left, right)) return 0;
        if (left is null && right is string text) return string.CompareOrdinal("", text);
        if (right is null && left is string other) return string.CompareOrdinal(other, "");
        if (left is null or bool || right is null or bool) return Truthy(left).CompareTo(Truthy(right));
        if (Accessible(left) || Accessible(right))
        {
            if (!Accessible(left)) return -1;
            if (!Accessible(right)) return 1;
            var count = EntryCount(left).CompareTo(EntryCount(right));
            if (count != 0) return count;
            foreach (var (key, value) in Entries(left))
            {
                if (!TryKey(right, key, out var candidate)) return 1;
                var order = CompareValues(value, candidate);
                if (order != 0) return order;
            }
            return 0;
        }
        if ((left is string || Integral(left) || Floating(left)) && (right is string || Integral(right) || Floating(right)))
            return CompareKeys(Convert.ToString(left, CultureInfo.InvariantCulture)!, Convert.ToString(right, CultureInfo.InvariantCulture)!);
        return Comparer<object>.Default.Compare(left, right);
    }
}
