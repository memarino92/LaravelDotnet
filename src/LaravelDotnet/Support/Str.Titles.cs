namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string Title(string value) => UnicodeCasing.Title(value);

    public static string Headline(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var words = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var parts = words.Length > 1 ? words : UcSplit(string.Join('_', words));
        var collapsed = string.Join('_', parts.Select(Title)).Replace('-', '_').Replace(' ', '_');
        return string.Join(' ', collapsed.Split('_').Where(part => part.Length > 0 && part != "0"));
    }
}
