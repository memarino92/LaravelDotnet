namespace LaravelDotnet.ConsoleSupport;

/// <summary>Creates console markup for sections, aligned blocks and width-limited messages.</summary>
public static class ConsoleFormatterHelper
{
    public const string Name = "formatter";
    public static string FormatSection(string section, string message, string style = "info")
    {
        ArgumentNullException.ThrowIfNull(section); ArgumentNullException.ThrowIfNull(message); ArgumentNullException.ThrowIfNull(style);
        return $"<{style}>[{section}]</{style}> {message}";
    }
    public static string FormatBlock(string message, string style, bool large = false)
    {
        ArgumentNullException.ThrowIfNull(message); return FormatBlock(new[] { message }, style, large);
    }
    public static string FormatBlock(IEnumerable<string> messages, string style, bool large = false)
    {
        ArgumentNullException.ThrowIfNull(messages); ArgumentNullException.ThrowIfNull(style);
        var lines = new List<string>(); var width = 0; var padding = large ? "  " : " ";
        foreach (var message in messages)
        {
            ArgumentNullException.ThrowIfNull(message); var escaped = ConsoleFormatter.Escape(message);
            lines.Add(padding + escaped + padding); width = Math.Max(width, checked(ConsoleHelper.Width(escaped) + padding.Length * 2));
        }
        var result = new List<string>();
        if (large) result.Add(new string(' ', width));
        foreach (var line in lines) result.Add(line + new string(' ', width - ConsoleHelper.Width(line)));
        if (large) result.Add(new string(' ', width));
        return string.Join("\n", result.Select(line => $"<{style}>{line}</{style}>"));
    }
    public static string Truncate(string message, int length, string suffix = "...")
    {
        ArgumentNullException.ThrowIfNull(message); ArgumentNullException.ThrowIfNull(suffix);
        return (long)length - ConsoleHelper.Width(suffix) > ConsoleHelper.Width(message) ? message : ConsoleHelper.SubstringToWidth(message, length) + suffix;
    }
}
