using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public partial class OutputStyle
{
    public const int MaximumLineLength = 120;
    private readonly int styledLineLength;

    public void Block(string message, string? type = null, string? style = null, string prefix = " ", bool padding = false, bool escape = true)
        => Block([message], type, style, prefix, padding, escape);
    public void Block(IEnumerable<string> messages, string? type = null, string? style = null, string prefix = " ", bool padding = false, bool escape = true)
        => RenderStyledBlock(messages, type, style, prefix, padding, escape, styledLineLength);

    internal void RenderStyledBlock(IEnumerable<string> messages, string? type, string? style, string prefix, bool padding, bool escape, int width)
    {
        ArgumentNullException.ThrowIfNull(messages); ArgumentNullException.ThrowIfNull(prefix);
        var values = SnapshotMessages(messages); PrependStyledBlock();
        var label = type is null ? "" : "[" + type + "] "; var indent = ConsoleHelper.Width(label);
        var prefixWidth = ConsoleHelper.Width(ConsoleHelper.RemoveDecoration(Formatter, prefix));
        var lines = WrapMessages(values, width - prefixWidth - indent, escape);
        var first = 0;
        if (padding && Decorated) { lines.Insert(0, ""); lines.Add(""); first = 1; }
        var styled = !string.IsNullOrEmpty(style) && style != "0";
        for (var index = 0; index < lines.Count; index++)
        {
            var line = prefix + (index == first ? label : new string(' ', indent)) + lines[index];
            var spaces = Math.Max(width - ConsoleHelper.Width(ConsoleHelper.RemoveDecoration(Formatter, line)), 0);
            line += styled && Decorated && spaces > 0 ? $"\u001b[{spaces}X\u001b[{spaces}C" : new string(' ', spaces);
            lines[index] = styled ? "<" + style + ">" + ConsoleFormatter.EscapeTrailingBackslash(line) + "</>" : line;
        }
        WriteLines(lines); NewLines();
    }

    public void OutlineBlock(string message, string? type = null, string? style = null, bool padding = true, bool escape = true)
        => OutlineBlock([message], type, style, padding, escape);
    public void OutlineBlock(IEnumerable<string> messages, string? type = null, string? style = null, bool padding = true, bool escape = true)
    {
        var values = SnapshotMessages(messages); PrependStyledBlock();
        var contentWidth = styledLineLength - 5; var lines = WrapMessages(values, contentWidth, escape);
        if (padding) { lines.Insert(0, ""); lines.Add(""); }
        var styled = !string.IsNullOrEmpty(style) && style != "0";
        var top = type is null ? " ┌" + new string('─', Math.Max(0, styledLineLength - 3)) + "┐"
            : " ┌─ " + type + " " + new string('─', Math.Max(0, styledLineLength - 6 - ConsoleHelper.Width(type))) + "┐";
        var result = new List<string> { styled ? "<" + style + ">" + top + "</>" : top };
        foreach (var line in lines)
        {
            var content = line + new string(' ', Math.Max(contentWidth - ConsoleHelper.Width(ConsoleHelper.RemoveDecoration(Formatter, line)), 0));
            result.Add(styled ? "<" + style + "> │ </>" + ConsoleFormatter.EscapeTrailingBackslash(content) + "<" + style + "> │</>" : " │ " + content + " │");
        }
        var bottom = " └" + new string('─', Math.Max(0, styledLineLength - 3)) + "┘";
        result.Add(styled ? "<" + style + ">" + bottom + "</>" : bottom);
        WriteLines(result); NewLines();
    }

    private static List<string> WrapMessages(string[] messages, int width, bool escape)
    {
        var lines = new List<string>();
        for (var index = 0; index < messages.Length; index++)
        {
            ArgumentNullException.ThrowIfNull(messages[index]);
            var message = escape ? ConsoleFormatter.Escape(messages[index]) : messages[index];
            lines.AddRange(ConsoleOutputWrapper.Wrap(message.Replace("\r\n", "\n", StringComparison.Ordinal), width).Split('\n'));
            if (messages.Length > 1 && index < messages.Length - 1) lines.Add("");
        }
        return lines;
    }

    private static string[] SnapshotMessages(IEnumerable<string> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var values = messages.ToArray(); foreach (var value in values) ArgumentNullException.ThrowIfNull(value);
        return values;
    }

    internal void PrependStyledBlock()
    {
        var history = FetchQuestionHistory(); NewLines(history.Length == 0 ? 1 : 2 - history.Count(character => character == '\n'));
    }
    private void PrependStyledText()
    {
        var history = FetchQuestionHistory(); if (history.Length != 0 && !history.EndsWith('\n')) NewLines();
    }
    public void Title(string message) => Heading(message, '=');
    public void Section(string message) => Heading(message, '-');
    private void Heading(string message, char underline)
    {
        ArgumentNullException.ThrowIfNull(message); PrependStyledBlock();
        var lines = ConsoleHelper.RemoveDecoration(Formatter, message).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        WriteLines(["<comment>" + ConsoleFormatter.EscapeTrailingBackslash(message) + "</>", "<comment>" + new string(underline, lines.Max(ConsoleHelper.Width)) + "</>"]);
        NewLines();
    }
    public void Text(string message) => Text([message]);
    public void Text(IEnumerable<string> messages)
    {
        var values = SnapshotMessages(messages); PrependStyledText(); foreach (var message in values) WriteLine(" " + message);
    }
    public void Listing(IEnumerable<string> elements)
    {
        var values = SnapshotMessages(elements); PrependStyledText();
        WriteLines(values.Select(element => " * " + (Str.IsMatch("#\n\\S#", element) ? Str.ReplaceMatches("#\n(?=[^\r\n])#", "\n   ", element) : element)));
        NewLines();
    }

    public void Comment(string message) => Comment([message]);
    public void Comment(IEnumerable<string> messages) => Block(messages, prefix: "<fg=default;bg=default> // </>", escape: false);
    public void Success(string message) => Success([message]);
    public void Success(IEnumerable<string> messages) => Block(messages, "OK", "fg=black;bg=green", padding: true);
    public void Error(string message) => Error([message]);
    public void Error(IEnumerable<string> messages) => Block(messages, "ERROR", "fg=white;bg=red", padding: true);
    public void Warning(string message) => Warning([message]);
    public void Warning(IEnumerable<string> messages) => Block(messages, "WARNING", "fg=black;bg=yellow", padding: true);
    public void Note(string message) => Note([message]);
    public void Note(IEnumerable<string> messages) => Block(messages, "NOTE", "fg=yellow", " ! ");
    public void Info(string message) => Info([message]);
    public void Info(IEnumerable<string> messages) => Block(messages, "INFO", "fg=green", padding: true);
    public void Caution(string message) => Caution([message]);
    public void Caution(IEnumerable<string> messages) => Block(messages, "CAUTION", "fg=white;bg=red", " ! ", true);
    public void OutlineSuccess(string message) => OutlineSuccess([message]);
    public void OutlineSuccess(IEnumerable<string> messages) => OutlineBlock(messages, "✅ Success", "fg=green");
    public void OutlineError(string message) => OutlineError([message]);
    public void OutlineError(IEnumerable<string> messages) => OutlineBlock(messages, "❌ Error", "fg=red");
    public void OutlineWarning(string message) => OutlineWarning([message]);
    public void OutlineWarning(IEnumerable<string> messages) => OutlineBlock(messages, "⚠️ Warning", "fg=yellow");
    public void OutlineNote(string message) => OutlineNote([message]);
    public void OutlineNote(IEnumerable<string> messages) => OutlineBlock(messages, "📝 Note", "fg=blue");
    public void OutlineInfo(string message) => OutlineInfo([message]);
    public void OutlineInfo(IEnumerable<string> messages) => OutlineBlock(messages, "ℹ️ Info", "fg=green");
    public void OutlineCaution(string message) => OutlineCaution([message]);
    public void OutlineCaution(IEnumerable<string> messages) => OutlineBlock(messages, "🚨 Caution", "fg=red");
}
