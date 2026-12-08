using System.Text;

namespace LaravelDotnet.Support;

public static partial class Arr
{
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
