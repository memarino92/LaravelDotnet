using System.Text;

namespace LaravelDotnet.Support;

public static partial class Arr
{
    public static string ToCssClasses(object? items) => string.Join(' ', CssEntries(items));

    public static string ToCssStyles(object? items) =>
        string.Join(' ', CssEntries(items).Select(style => Str.Finish(style, ";")));

    private static IEnumerable<string> CssEntries(object? items)
    {
        if (items is null) yield break;
        var entries = Accessible(items) ? Entries(items) : [KeyValuePair.Create<string, object?>("0", items)];
        foreach (var (key, value) in entries)
        {
            var numeric = key.TrimEnd(' ', '\t', '\r', '\n', '\f', '\v');
            if (numeric.Length != 0 && PhpNumber.NumericPrefix().Match(numeric).Length == numeric.Length)
                yield return Str.StringValue(value);
            else if (value switch
            {
                null or false or "" or "0" => false,
                sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal =>
                    Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture) != 0,
                _ when Accessible(value) => EntryCount(value) != 0,
                _ => true
            }) yield return key;
        }
    }

    public static string Join(IEnumerable<string?> values, string glue, string finalGlue = "")
    {
        if (finalGlue.Length == 0) return string.Join(glue, values);
        using var items = values.GetEnumerator();
        if (!items.MoveNext()) return "";
        var result = new StringBuilder(items.Current);
        if (!items.MoveNext()) return result.ToString();
        var last = items.Current;
        while (items.MoveNext())
        {
            result.Append(glue).Append(last);
            last = items.Current;
        }
        return result.Append(finalGlue).Append(last).ToString();
    }
}
