using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>A host input capability for component questions; readers remain caller-owned.</summary>
public interface IConsoleComponentQuestionInput
{
    ValueTask<string?> ReadAsync(bool multiline, bool hidden, bool hiddenFallback, Func<string, IEnumerable<string>>? completion, CancellationToken cancellationToken);
}

public partial class ConsoleComponents
{
    public TextReader Input { get; set; } = TextReader.Null;
    public CommandInput InputState { get; set; } = new();
    public IConsoleComponentQuestionInput? QuestionInput { get; set; }
    public bool WindowsQuestionPlatform { get; set; } = OperatingSystem.IsWindows();
    internal CancellationToken QuestionCancellation { get; set; }
    private int asking;
    public ValueTask<string?> AskAsync(string question, string? defaultValue = null, bool multiline = false, CancellationToken cancellationToken = default) => AskTextAsync(question, defaultValue, multiline, false, true, null, cancellationToken);
    public ValueTask<string?> SecretAsync(string question, bool fallback = true, CancellationToken cancellationToken = default) => AskTextAsync(question, null, false, true, fallback, null, cancellationToken);
    public ValueTask<string?> AskWithCompletionAsync(string question, IEnumerable<string> choices, string? defaultValue = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(choices); var values = choices.ToArray(); return AskTextAsync(question, defaultValue, false, false, true, _ => values, cancellationToken);
    }
    public ValueTask<string?> AskWithCompletionAsync(string question, Func<string, IEnumerable<string>> choices, string? defaultValue = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(choices); return AskTextAsync(question, defaultValue, false, false, true, choices, cancellationToken);
    }
    private async ValueTask<string?> AskTextAsync(string question, string? fallback, bool multiline, bool hidden, bool hiddenFallback, Func<string, IEnumerable<string>>? completion, CancellationToken token)
    {
        return (string?)await AskCoreAsync(question, fallback, multiline, hidden, hiddenFallback, completion, null, false, null, token).ConfigureAwait(false);
    }
    public async ValueTask<bool> ConfirmAsync(string question, bool defaultValue = false, CancellationToken cancellationToken = default)
    {
        var result = await AskCoreAsync(question, defaultValue, false, false, true, null, null, false, null, cancellationToken, confirmation: true).ConfigureAwait(false);
        return result is true;
    }
    public ValueTask<object?> ChoiceAsync(string question, object choices, object? defaultValue = null, int? attempts = null, bool multiple = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(choices); var entries = Arr.IterableEntries(choices).ToArray();
        if (entries.Length == 0) throw new InvalidOperationException("Choice question must have at least 1 choice available.");
        if (attempts is <= 0) throw new ArgumentException("Maximum number of attempts must be a positive value.");
        return AskCoreAsync(question, defaultValue, false, false, true, _ => entries.Select(pair => Text(pair.Value)), entries, multiple, attempts, cancellationToken);
    }
    private static string Text(object? value) => ConsoleTextValue.Read(value, "Question values must be scalar or string-convertible.", nameof(value)) ?? "";
    private static string Trim(string value) => value.Trim(' ', '\t', '\r', '\n', '\0', '\v');
    private sealed class MissingInput : InvalidOperationException { internal MissingInput() : base("Aborted.") { } }
    private async ValueTask<object?> AskCoreAsync(string question, object? fallback, bool multiline, bool hidden, bool hiddenFallback, Func<string, IEnumerable<string>>? completion, KeyValuePair<string, object?>[]? choices, bool multiple, int? attempts, CancellationToken token, bool confirmation = false)
    {
        ArgumentNullException.ThrowIfNull(question); if (!token.CanBeCanceled) token = QuestionCancellation; token.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref asking, 1, 0) != 0) throw new InvalidOperationException("A component question is already running.");
        try { return await AskQuestionCoreAsync(question, fallback, multiline, hidden, hiddenFallback, completion, choices, multiple, attempts, token, confirmation).ConfigureAwait(false); }
        finally { output.QuestionFinished(); Volatile.Write(ref asking, 0); }
    }
    private async ValueTask<object?> AskQuestionCoreAsync(string question, object? fallback, bool multiline, bool hidden, bool hiddenFallback, Func<string, IEnumerable<string>>? completion, KeyValuePair<string, object?>[]? choices, bool multiple, int? attempts, CancellationToken token, bool confirmation)
    {
        ArgumentNullException.ThrowIfNull(question); if (!token.CanBeCanceled) token = QuestionCancellation; token.ThrowIfCancellationRequested();
        object? Normalize(object? answer)
        {
            if (confirmation) return answer is bool boolean ? boolean : Text(answer).Length == 0 ? fallback is true : Text(answer)[0] is 'y' or 'Y';
            return choices is null ? answer : Validate(choices, answer, multiple);
        }
        if (!InputState.IsInteractive) return fallback is null ? null : Normalize(fallback);
        PrependBlock(); ConsoleProgressBar.PauseAll();
        object? result;
        try
        {
            ArgumentException? last = null; var remaining = attempts;
            while (true)
            {
                token.ThrowIfCancellationRequested(); if (last is not null) WriteQuestionError(last.Message);
                try
                {
                    WriteQuestion(question, fallback, multiline, choices, confirmation);
                    var answer = await ReadQuestionAsync(multiline, hidden, hiddenFallback, completion, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested(); if (answer is null) throw new MissingInput();
                    if (hidden) { if (Encoding.UTF8.GetByteCount(answer) == 4095) WriteQuestionBlock("The value was possibly truncated by your shell or terminal emulator", "WARNING", "fg=black;bg=yellow"); output.WriteLine(); }
                    answer = Trim(answer); result = Normalize(answer.Length == 0 ? fallback : answer); break;
                }
                catch (MissingInput)
                {
                    if (last is not null) ExceptionDispatchInfo.Throw(last);
                    InputState.IsInteractive = false; if (fallback is null) throw;
                    result = Normalize(fallback); break;
                }
                catch (ArgumentException error) when (choices is not null)
                {
                    last = error; if (remaining is not null && --remaining <= 0) throw;
                }
            }
        }
        finally { ConsoleProgressBar.ResumeAll(); }
        if (InputState.IsInteractive) { output.NewLines(); output.AddQuestionHistory("\n"); }
        return result;
    }
    private void PrependBlock()
    {
        var chars = output.FetchQuestionHistory(); output.NewLines(chars.Length == 0 ? 1 : 2 - chars.Count(character => character == '\n'));
    }
    private void WriteQuestion(string question, object? fallback, bool multiline, KeyValuePair<string, object?>[]? choices, bool confirmation)
    {
        var text = ConsoleFormatter.EscapeTrailingBackslash(question);
        if (text.Length == 0 || text[^1] is not ('?' or ':' or '!' or '.')) text += ":";
        text = "  <fg=default;options=bold>" + text + "</></>";
        if (multiline) text += " (press " + (WindowsQuestionPlatform ? "<comment>Ctrl+Z</comment> then <comment>Enter</comment>" : "<comment>Ctrl+D</comment>") + " to continue)";
        if (fallback is null) text = "<info>" + text + "</info>";
        else if (confirmation) text = "<info>" + text + " (yes/no)</info> [<comment>" + (fallback is true ? "yes" : "no") + "</comment>]";
        else
        {
            var value = fallback;
            if (choices is not null) { var key = fallback is bool flag ? flag ? "1" : "0" : Text(fallback); var found = choices.FirstOrDefault(pair => pair.Key == key); if (found.Key is not null) value = found.Value; }
            text = "<info>" + text + "</info> [<comment>" + ConsoleFormatter.Escape(Text(value)) + "</comment>]";
        }
        output.WriteLine(text);
        if (choices is not null) foreach (var choice in choices) TwoColumnDetail(choice.Value, choice.Key);
        output.Write("<options=bold>❯ </>");
    }
    private static object? Validate(KeyValuePair<string, object?>[] choices, object? selected, bool multiple)
    {
        var answer = Text(selected); var parts = multiple ? answer.Split(',') : [answer];
        if (multiple && parts.Any(part => part.Length == 0)) throw new ArgumentException($"Value \"{answer}\" is invalid");
        var associative = choices.Where((pair, index) => pair.Key != index.ToString(CultureInfo.InvariantCulture)).Any(); var result = new List<object?>();
        foreach (var raw in parts)
        {
            var value = Trim(raw); var matches = choices.Where(pair => pair.Value is string text && text == value).ToArray();
            if (matches.Length > 1) throw new ArgumentException($"The provided answer is ambiguous. Value should be one of \"{string.Join("\" or \"", matches.Select(pair => pair.Key))}\".");
            var match = matches.Length > 0 ? matches[0] : choices.FirstOrDefault(pair => Text(pair.Value) == value);
            if (match.Key is null) match = choices.FirstOrDefault(pair => pair.Key == value && pair.Value is not null);
            if (match.Key is null) throw new ArgumentException($"Value \"{value}\" is invalid");
            result.Add(associative ? match.Key : match.Value);
        }
        return multiple ? result.ToArray() : result[0];
    }
    private void WriteQuestionError(string message)
    {
        output.NewLines(); WriteQuestionBlock(message, "ERROR", "fg=white;bg=red");
    }
    private void WriteQuestionBlock(string message, string type, string style)
    {
        PrependBlock();
        var label = "[" + type + "] ";
        var width = Math.Min((terminalWidth() == 0 ? 120 : terminalWidth()) - (WindowsQuestionPlatform ? 1 : 0), 120);
        var wrapped = ConsoleOutputWrapper.Wrap(ConsoleFormatter.Escape(message).Replace("\r\n", "\n", StringComparison.Ordinal), width - 1 - label.Length).Split('\n').ToList();
        var first = 0; if (output.Decorated) { wrapped.Insert(0, ""); wrapped.Add(""); first = 1; }
        for (var index = 0; index < wrapped.Count; index++)
        {
            var line = " " + (index == first ? label : new string(' ', label.Length)) + wrapped[index]; var padding = Math.Max(width - ConsoleHelper.Width(ConsoleHelper.RemoveDecoration(output.Formatter, line)), 0);
            line += output.Decorated && padding > 0 ? $"\u001b[{padding}X\u001b[{padding}C" : new string(' ', padding);
            output.WriteLine("<" + style + ">" + ConsoleFormatter.EscapeTrailingBackslash(line) + "</>");
        }
        output.NewLines();
    }
    private ValueTask<string?> ReadQuestionAsync(bool multiline, bool hidden, bool hiddenFallback, Func<string, IEnumerable<string>>? completion, CancellationToken token) =>
        QuestionInput is not null ? QuestionInput.ReadAsync(multiline, hidden, hiddenFallback, completion, token) : ReferenceEquals(Input, Console.In) && !Console.IsInputRedirected ? ReadTerminalAsync(multiline, hidden, hiddenFallback, token) : ReadStreamAsync(Input, multiline, token);
    private static async ValueTask<string?> ReadTerminalAsync(bool multiline, bool hidden, bool hiddenFallback, CancellationToken token)
    {
        var text = new StringBuilder();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            bool ready;
            try { ready = Console.KeyAvailable; }
            catch (Exception error) when (error is IOException or InvalidOperationException or PlatformNotSupportedException)
            {
                if (hidden && !hiddenFallback) throw new InvalidOperationException("Unable to hide the response.", error);
                return await ReadStreamAsync(Console.In, multiline, token).ConfigureAwait(false);
            }
            if (!ready) { await System.Threading.Tasks.Task.Delay(10, token).ConfigureAwait(false); continue; }
            var key = Console.ReadKey(intercept: true);
            if (key.KeyChar is '\u0004' or '\u001a') return multiline ? text.ToString() : text.Length == 0 ? null : text.ToString();
            if (key.Key == ConsoleKey.Enter)
            {
                if (!hidden) Console.Out.WriteLine(); if (!multiline) return text.ToString(); text.Append('\n'); continue;
            }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (text.Length > 0) { text.Length--; if (!hidden) Console.Out.Write("\b \b"); }
                continue;
            }
            if (!char.IsControl(key.KeyChar)) { text.Append(key.KeyChar); if (!hidden) Console.Out.Write(key.KeyChar); }
        }
    }
    private static async ValueTask<string?> ReadStreamAsync(TextReader input, bool multiline, CancellationToken token)
    {
        var text = new StringBuilder(); var buffer = new char[1];
        while (await input.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false) > 0) { if (multiline && buffer[0] == '\u0004') return text.ToString(); text.Append(buffer[0]); if (!multiline && buffer[0] == '\n') return text.ToString(); }
        return text.Length == 0 ? null : text.ToString();
    }
}
