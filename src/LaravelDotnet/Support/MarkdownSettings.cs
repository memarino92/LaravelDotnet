using System.Collections;

namespace LaravelDotnet.Support;

internal sealed class MarkdownSettings
{
    private readonly Dictionary<string, object?> values;
    internal MarkdownSettings(object? options = null)
    {
        if (options is null) values = new(StringComparer.Ordinal);
        else if (options is IEnumerable and not string and not byte[] || options is IArrayable) values = Arr.CopyMap(Arr.IterableEntries(options));
        else throw new ArgumentException("Markdown options must be array or dictionary entries.", nameof(options));
    }
    private bool Find(string path, out object? value)
    {
        object? current = values;
        foreach (var segment in path.Split('/'))
        {
            if (current is not IEnumerable || current is string or byte[]) throw Invalid(path);
            var entries = Arr.IterableEntries(current).ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
            if (!entries.TryGetValue(segment, out current)) { value = null; return false; }
        }
        value = current;
        return true;
    }
    internal static ArgumentException Invalid(string path) => new($"Invalid Markdown option [{path}].", "options");
    internal string Text(string path, string fallback) => !Find(path, out var value) ? fallback : value is string text ? text : throw Invalid(path);
    internal bool Flag(string path, bool fallback) => !Find(path, out var value) ? fallback : value is bool flag ? flag : throw Invalid(path);
    internal long Integer(string path, long fallback)
    {
        if (!Find(path, out var value)) return fallback;
        return value switch { byte number => number, sbyte number => number, short number => number, ushort number => number, int number => number, uint number => number, long number => number, ulong number when number <= long.MaxValue => (long)number, _ => throw Invalid(path) };
    }
    internal string[] Strings(string path, string[] fallback)
    {
        if (!Find(path, out var value)) return fallback;
        if (value is not IEnumerable || value is string or byte[]) throw Invalid(path);
        return Arr.IterableEntries(value).Select(entry => entry.Value is string text ? text : throw Invalid(path)).ToArray();
    }
    internal Dictionary<string, object?> Map(string path, Dictionary<string, object?> fallback)
    {
        if (!Find(path, out var value)) return fallback;
        if (value is not IEnumerable || value is string or byte[]) throw Invalid(path);
        return Arr.CopyMap(Arr.IterableEntries(value));
    }
    internal string BlockSeparator => Text("renderer/block_separator", "\n");
    internal string InnerSeparator => Text("renderer/inner_separator", "\n");
    internal string SoftBreak => Text("renderer/soft_break", "\n");
    internal string HtmlInput
    {
        get { var value = Text("html_input", "allow"); return value is "allow" or "strip" or "escape" ? value : throw Invalid("html_input"); }
    }
    internal bool AllowUnsafeLinks => Flag("allow_unsafe_links", true);
    internal bool CanUseEmphasis(int count) => count >= 2 ? Flag("commonmark/enable_strong", true) : Flag("commonmark/enable_em", true);
    internal bool HasEmphasis(char character) => character switch { '*' => Flag("commonmark/use_asterisk", true), '_' => Flag("commonmark/use_underscore", true), _ => true };
}
