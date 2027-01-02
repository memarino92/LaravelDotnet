using System.Text;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public interface IConsoleFormatStyle
{
    string Apply(string text);
    IConsoleFormatStyle Clone();
}

public sealed class ConsoleStyleStack(IConsoleFormatStyle? emptyStyle = null)
{
    private readonly List<IConsoleFormatStyle> styles = [];
    private IConsoleFormatStyle empty = emptyStyle ?? new ConsoleFormatStyle();
    public IConsoleFormatStyle EmptyStyle { get => empty; set => empty = value ?? throw new ArgumentNullException(nameof(value)); }
    public IConsoleFormatStyle Current => styles.Count == 0 ? empty : styles[^1];
    public void Reset() => styles.Clear();
    public void Push(IConsoleFormatStyle style) { ArgumentNullException.ThrowIfNull(style); styles.Add(style); }
    public IConsoleFormatStyle Pop(IConsoleFormatStyle? style = null)
    {
        if (styles.Count == 0) return empty;
        if (style is null) { var last = styles[^1]; styles.RemoveAt(styles.Count - 1); return last; }
        for (var index = styles.Count - 1; index >= 0; index--)
            if (style.Apply("") == styles[index].Apply("")) { var found = styles[index]; styles.RemoveRange(index, styles.Count - index); return found; }
        throw new ArgumentException("Incorrectly nested style tag found.");
    }
    public ConsoleStyleStack Clone()
    {
        var copy = new ConsoleStyleStack(empty); copy.styles.AddRange(styles); return copy;
    }
}

/// <summary>Stateful console markup formatting, ANSI decoration and terminal-column wrapping.</summary>
public sealed partial class ConsoleFormatter
{
    private static readonly Regex Tags = new(@"(?<!\\)<(?:(?<open>[A-Za-z](?>(?:[^\\<>]+|\\.))*)|/(?<close>[A-Za-z][^<>]*)?)>", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex Attributes = new(@"([^=]+)=([^;]+)(;|$)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private readonly Dictionary<string, IConsoleFormatStyle> styles = new(StringComparer.Ordinal);
    private readonly ConsoleColorMode mode;
    private readonly bool? hyperlinks;
    public ConsoleFormatter(bool decorated = false, IEnumerable<KeyValuePair<string, IConsoleFormatStyle>>? styles = null, ConsoleColorMode? colorMode = null, bool? supportsHyperlinks = null)
    {
        Decorated = decorated; hyperlinks = supportsHyperlinks;
        var empty = new ConsoleFormatStyle(colorMode: colorMode, supportsHyperlinks: supportsHyperlinks); mode = empty.ColorMode; StyleStack = new(empty);
        SetStyle("error", NewStyle("white", "red")); SetStyle("info", NewStyle("green")); SetStyle("comment", NewStyle("yellow")); SetStyle("question", NewStyle("black", "cyan"));
        if (styles is not null) foreach (var pair in styles) SetStyle(pair.Key, pair.Value);
    }
    public bool Decorated { get; set; }
    public ConsoleStyleStack StyleStack { get; private set; }
    private ConsoleFormatStyle NewStyle(string? foreground = null, string? background = null) => new(foreground, background, colorMode: mode, supportsHyperlinks: hyperlinks);
    public bool HasStyle(string name) { ArgumentNullException.ThrowIfNull(name); return styles.ContainsKey(Lower(name)); }
    public IConsoleFormatStyle GetStyle(string name) => HasStyle(name) ? styles[Lower(name)] : throw new ArgumentException($"Undefined style: \"{name}\".");
    public ConsoleFormatter SetStyle(string name, IConsoleFormatStyle style) { ArgumentNullException.ThrowIfNull(name); ArgumentNullException.ThrowIfNull(style); styles[Lower(name)] = style; return this; }
    public ConsoleFormatter Clone()
    {
        var copy = new ConsoleFormatter(Decorated, colorMode: mode, supportsHyperlinks: hyperlinks) { StyleStack = StyleStack.Clone() };
        copy.styles.Clear(); foreach (var pair in styles) copy.styles.Add(pair.Key, pair.Value.Clone()); return copy;
    }
    public static string Escape(string text) { ArgumentNullException.ThrowIfNull(text); return EscapeTrailingBackslash(text.Replace("<", "\\<", StringComparison.Ordinal).Replace(">", "\\>", StringComparison.Ordinal)); }
    public static string EscapeTrailingBackslash(string text)
    {
        ArgumentNullException.ThrowIfNull(text); if (!text.EndsWith('\\')) return text;
        var trimmed = text.TrimEnd('\\'); return trimmed.Replace("\0", "", StringComparison.Ordinal) + new string('\0', text.Length - trimmed.Length);
    }
    public string Format(string? message) => FormatAndWrap(message, 0);
    public string Format(object? message)
    {
        if (message is null) return Format((string?)null);
        if (Arr.Accessible(message) || message.GetType() == typeof(object)) throw new ArgumentException("The message must be a string, scalar or string-convertible value.", nameof(message));
        return Format(DataString.Read(message, strict: false));
    }
    public string FormatAndWrap(string? message, int width)
    {
        if (message is null) return "";
        var output = new StringBuilder(message.Length); var offset = 0; var lineLength = 0; var lineBreak = false;
        foreach (Match match in Tags.Matches(message))
        {
            output.Append(ApplyCurrent(message[offset..match.Index], width, ref lineLength, ref lineBreak)); offset = match.Index + match.Length;
            var open = match.Value[1] != '/'; var tag = match.Groups[open ? "open" : "close"].Value;
            if (!open && tag.Length == 0) StyleStack.Pop();
            else if (CreateStyle(tag) is not { } style) output.Append(ApplyCurrent(match.Value, width, ref lineLength, ref lineBreak));
            else if (open) StyleStack.Push(style);
            else StyleStack.Pop(style);
        }
        output.Append(ApplyCurrent(message[offset..], width, ref lineLength, ref lineBreak));
        if (lineBreak) output.Append('\n');
        var result = output.ToString();
        if (width != 0 && result.Contains('\r')) result = RestoreCrLf.Replace(result, "$1\r");
        return result.Replace('\0', '\\');
    }
    private IConsoleFormatStyle? CreateStyle(string tag)
    {
        if (styles.TryGetValue(Lower(tag), out var known)) return known;
        var attributes = Attributes.Matches(tag); if (attributes.Count == 0) return null;
        var style = NewStyle();
        foreach (Match attribute in attributes)
        {
            var name = Lower(attribute.Groups[1].Value); var value = attribute.Groups[2].Value;
            switch (name)
            {
                case "fg": style.SetForeground(Lower(value)); break;
                case "bg": style.SetBackground(Lower(value)); break;
                case "href": style.SetHref(UnescapeAngles(value)); break;
                case "options": foreach (var option in Lower(value).Split([',', ';'], StringSplitOptions.RemoveEmptyEntries)) style.SetOption(option); break;
                default: return null;
            }
        }
        return style;
    }
    private static string Lower(string value) => string.Create(value.Length, value, static (span, source) => { for (var index = 0; index < source.Length; index++) span[index] = source[index] is >= 'A' and <= 'Z' ? (char)(source[index] + 32) : source[index]; });
    private static string UnescapeAngles(string value) => value.Replace("\\<", "<", StringComparison.Ordinal).Replace("\\>", ">", StringComparison.Ordinal);
}
