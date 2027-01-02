using System.Text;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Symfony-compatible key editing over a console keyboard or a caller-owned raw key stream.</summary>
public sealed class ConsoleTerminalQuestionInput : IConsoleComponentQuestionInput
{
    private readonly TextReader? input;
    private readonly OutputStyle output;
    private readonly Queue<char> pending = new();
    private int reading;

    public ConsoleTerminalQuestionInput(TextWriter output) => this.output = output as OutputStyle ?? new OutputStyle(output);
    public ConsoleTerminalQuestionInput(TextReader input, TextWriter output) : this(output) => this.input = input ?? throw new ArgumentNullException(nameof(input));

    public ValueTask<string?> ReadAsync(bool multiline, bool hidden, bool hiddenFallback, Func<string, IEnumerable<string>>? completion, CancellationToken cancellationToken)
        => ReadAsync(new(multiline, hidden, hiddenFallback, completion), cancellationToken);

    public async ValueTask<string?> ReadAsync(ConsoleQuestionReadOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options); cancellationToken.ThrowIfCancellationRequested();
        if (options.Hidden && options.Completion is not null) throw new InvalidOperationException("A hidden question cannot use the autocompleter.");
        if (Interlocked.CompareExchange(ref reading, 1, 0) != 0) throw new InvalidOperationException("A terminal question is already running.");
        try
        {
            return options.Completion is not null
                ? await CompleteAsync(options, cancellationToken).ConfigureAwait(false)
                : await ReadPlainAsync(options, cancellationToken).ConfigureAwait(false);
        }
        finally { Volatile.Write(ref reading, 0); }
    }

    private async ValueTask<char?> ReadCharacterAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (pending.TryDequeue(out var next)) return next;
        if (input is not null)
        {
            var buffer = new char[1];
            return await input.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false) == 0 ? null : buffer[0];
        }
        while (!Console.KeyAvailable) await Task.Delay(10, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var sequence = EncodeKey(Console.ReadKey(intercept: true));
        foreach (var character in sequence.AsSpan(1)) pending.Enqueue(character);
        return sequence[0];
    }

    internal static string EncodeKey(ConsoleKeyInfo key)
    {
        var modifier = 1 + (key.Modifiers.HasFlag(ConsoleModifiers.Shift) ? 1 : 0)
            + (key.Modifiers.HasFlag(ConsoleModifiers.Alt) ? 2 : 0) + (key.Modifiers.HasFlag(ConsoleModifiers.Control) ? 4 : 0);
        string Cursor(char final) => modifier == 1 ? "\u001b[" + final : "\u001b[1;" + modifier + final;
        string Tilde(int number) => "\u001b[" + number + (modifier == 1 ? "" : ";" + modifier) + "~";
        return key.Key switch
        {
            ConsoleKey.UpArrow => Cursor('A'), ConsoleKey.DownArrow => Cursor('B'), ConsoleKey.LeftArrow => Cursor('D'), ConsoleKey.RightArrow => Cursor('C'),
            ConsoleKey.Delete => Tilde(3), ConsoleKey.Home => Cursor('H'), ConsoleKey.End => Cursor('F'),
            ConsoleKey.PageUp => Tilde(5), ConsoleKey.PageDown => Tilde(6), ConsoleKey.Insert => Tilde(2),
            ConsoleKey.Tab when key.Modifiers.HasFlag(ConsoleModifiers.Shift) => modifier == 2 ? "\u001b[Z" : Cursor('Z'),
            ConsoleKey.Backspace => "\u007f", ConsoleKey.Enter => "\n", _ => key.KeyChar.ToString()
        };
    }

    private async ValueTask<string?> CompleteAsync(ConsoleQuestionReadOptions options, CancellationToken token)
    {
        var complete = options.Completion!;
        var full = ""; var answer = ""; var position = 0; var offset = -1;
        var matches = complete(answer).ToList(); var count = matches.Count;
        output.Formatter.SetStyle("hl", new ConsoleFormatStyle("black", "white"));
        while (true)
        {
            var character = await ReadCharacterAsync(token).ConfigureAwait(false);
            if (character is null)
            {
                if (answer.Length == 0 && !options.HasDefault) throw new ConsoleQuestionAbortedException("Aborted while asking: " + options.Question);
                return full;
            }
            if (character == '\u007f')
            {
                if (count == 0 && position != 0)
                {
                    position--;
                    var last = Str.MatchAll(@"#\X#u", full).All().Values.LastOrDefault() as string ?? "";
                    output.Write($"\u001b[{ConsoleHelper.Width(last)}D");
                    full = ConsoleHelper.Substring(full, 0, position);
                }
                if (position == 0) { offset = -1; matches = complete(answer).ToList(); count = matches.Count; }
                else count = 0;
                answer = ConsoleHelper.Substring(answer, 0, position);
            }
            else if (character == '\u001b')
            {
                var second = await ReadCharacterAsync(token).ConfigureAwait(false);
                var third = await ReadCharacterAsync(token).ConfigureAwait(false);
                if (second == '[')
                {
                    var final = third;
                    while (final is >= '\u0020' and <= '\u003f') final = await ReadCharacterAsync(token).ConfigureAwait(false);
                }
                if (third is 'A' or 'B')
                {
                    if (third == 'A' && offset == -1) offset = 0;
                    if (count == 0) continue;
                    offset = (count + offset + (third == 'A' ? -1 : 1)) % count;
                }
            }
            else if (character < 32)
            {
                if (character is '\t' or '\n')
                {
                    if (count > 0 && offset != -1)
                    {
                        answer = matches[offset];
                        var recent = MostRecent(full, options.Multiple);
                        var bytes = Encoding.UTF8.GetBytes(answer);
                        var rest = Encoding.UTF8.GetString(bytes.AsSpan(Math.Min(Encoding.UTF8.GetByteCount(recent), bytes.Length)));
                        output.Write(rest); full += rest; position = ConsoleHelper.Length(full);
                        matches = complete(answer).Where(match => answer.Length == 0 || match.StartsWith(answer, StringComparison.Ordinal)).ToList();
                        count = matches.Count; offset = -1;
                    }
                    if (character == '\n') { output.Write("\n"); return full; }
                    count = 0;
                }
                continue;
            }
            else
            {
                var entered = character.Value.ToString();
                if (char.IsHighSurrogate(character.Value))
                {
                    var low = await ReadCharacterAsync(token).ConfigureAwait(false);
                    if (low is not null) entered += low.Value;
                }
                output.Write(entered); answer += entered; full += entered; position++;
                var prefix = options.Multiple ? MostRecent(full, true) : answer;
                matches = complete(answer).Where(value => value.StartsWith(prefix, StringComparison.Ordinal)).ToList(); count = matches.Count; offset = 0;
            }
            output.Write("\u001b[K");
            if (count > 0 && offset != -1)
            {
                output.Write("\u001b7");
                var bytes = Encoding.UTF8.GetBytes(matches[offset]); var entered = Encoding.UTF8.GetByteCount(MostRecent(full, options.Multiple));
                var suggestion = Encoding.UTF8.GetString(bytes.AsSpan(Math.Min(entered, bytes.Length)));
                output.Write("<hl>" + ConsoleFormatter.EscapeTrailingBackslash(suggestion) + "</hl>");
                output.Write("\u001b8");
            }
        }
    }

    private static string MostRecent(string entered, bool multiple)
    {
        if (!multiple || !entered.Contains(',')) return entered;
        var last = entered[(entered.LastIndexOf(',') + 1)..].Trim(' ', '\t', '\r', '\n', '\0', '\v');
        return last.Length == 0 ? entered : last;
    }

    private async ValueTask<string?> ReadPlainAsync(ConsoleQuestionReadOptions options, CancellationToken token)
    {
        var text = new StringBuilder();
        while (true)
        {
            char? character;
            try { character = await ReadCharacterAsync(token).ConfigureAwait(false); }
            catch (Exception error) when (input is null && error is IOException or InvalidOperationException or PlatformNotSupportedException)
            {
                if (options.Hidden && !options.HiddenFallback) throw new InvalidOperationException("Unable to hide the response.", error);
                return await Console.In.ReadLineAsync(token).ConfigureAwait(false);
            }
            if (character is null || character is '\u0004' or '\u001a') return options.Multiline || text.Length != 0 ? text.ToString() : null;
            if (character == '\u001b')
            {
                var second = await ReadCharacterAsync(token).ConfigureAwait(false);
                var third = await ReadCharacterAsync(token).ConfigureAwait(false);
                if (second == '[') while (third is >= '\u0020' and <= '\u003f') third = await ReadCharacterAsync(token).ConfigureAwait(false);
                continue;
            }
            if (character == '\n')
            {
                if (!options.Hidden) output.Write(output.NewLine);
                if (!options.Multiline) return text.ToString();
                text.Append('\n'); continue;
            }
            if (character is '\u007f' or '\b')
            {
                if (text.Length > 0)
                {
                    var previous = text.ToString(); var length = ConsoleHelper.Length(previous); text.Clear().Append(ConsoleHelper.Substring(previous, 0, length - 1));
                    if (!options.Hidden) { var width = ConsoleHelper.Width(ConsoleHelper.Substring(previous, length - 1)); output.Write($"\u001b[{width}D\u001b[K"); }
                }
                continue;
            }
            if (!char.IsControl(character.Value)) { text.Append(character.Value); if (!options.Hidden) output.Write(character.Value); }
        }
    }
}
