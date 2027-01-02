using System.Text;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Console output thresholds shared by nested output styles.</summary>
public enum ConsoleVerbosity { Silent = 8, Quiet = 16, Normal = 32, Verbose = 64, VeryVerbose = 128, Debug = 256 }

[Flags]
public enum ConsoleOutputOptions { Normal = 1, Raw = 2, Plain = 4, Quiet = 16, NormalVerbosity = 32, Verbose = 64, VeryVerbose = 128, Debug = 256 }

/// <summary>A non-owning text writer with Laravel newline tracking and verbosity filtering.</summary>
public partial class OutputStyle : TextWriter
{
    private readonly TextWriter output;
    private ConsoleVerbosity verbosity = ConsoleVerbosity.Normal;
    private int newLinesWritten = 1;
    private bool newLineWritten;
    private ConsoleFormatter formatter = new();
    private readonly ConsoleFormatter historyFormatter;
    private readonly Func<int> terminalWidth;
    private byte[] questionHistory = [];

    public OutputStyle(TextWriter output) : this(output, null) { }
    public OutputStyle(TextWriter output, Func<int>? terminalWidth, bool? windowsPlatform = null)
    {
        this.output = output ?? throw new ArgumentNullException(nameof(output));
        historyFormatter = (output is OutputStyle style ? style.Formatter : formatter).Clone(); historyFormatter.Decorated = false;
        this.terminalWidth = terminalWidth ?? ConsoleTerminalWidth.Read;
        var width = this.terminalWidth();
        styledLineLength = Math.Min((width == 0 ? MaximumLineLength : width) - ((windowsPlatform ?? OperatingSystem.IsWindows()) ? 1 : 0), MaximumLineLength);
    }
    public TextWriter GetOutput() => output;
    public virtual ConsoleFormatter Formatter
    {
        get => output is OutputStyle style ? style.Formatter : formatter;
        set { ArgumentNullException.ThrowIfNull(value); if (output is OutputStyle style) style.Formatter = value; else formatter = value; }
    }
    public virtual bool Decorated { get => !ReferenceEquals(output, TextWriter.Null) && Formatter.Decorated; set { if (!ReferenceEquals(output, TextWriter.Null)) Formatter.Decorated = value; } }
    public TextWriter AsRawWriter() => new RawWriter(this);
    internal static TextWriter Raw(TextWriter writer) => writer is OutputStyle style ? style.AsRawWriter() : writer;
    public override Encoding Encoding => output.Encoding;
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string NewLine { get => output.NewLine; set => output.NewLine = value; }
    public virtual ConsoleVerbosity Verbosity
    {
        get => ReferenceEquals(output, TextWriter.Null) ? ConsoleVerbosity.Silent : output is OutputStyle style ? style.Verbosity : verbosity;
        set { if (ReferenceEquals(output, TextWriter.Null)) return; if (output is OutputStyle style) style.Verbosity = value; else verbosity = value; }
    }
    public bool IsSilent => Verbosity == ConsoleVerbosity.Silent;
    public bool IsQuiet => Verbosity == ConsoleVerbosity.Quiet;
    public bool IsVerbose => Verbosity >= ConsoleVerbosity.Verbose;
    public bool IsVeryVerbose => Verbosity >= ConsoleVerbosity.VeryVerbose;
    public bool IsDebug => Verbosity >= ConsoleVerbosity.Debug;
    private OutputStyle? NestedNewLineSource => output is OutputStyle style and not (ConsoleOutput or BufferedOutput or ConsoleSectionOutput) ? style : null;
    public int NewLinesWritten => NestedNewLineSource?.NewLinesWritten ?? newLinesWritten;
    public bool NewLineWritten => newLineWritten || NestedNewLineSource is { NewLineWritten: true };

    public void WriteMessage(string message, bool newline = false, ConsoleVerbosity minimum = ConsoleVerbosity.Normal)
    {
        ArgumentNullException.ThrowIfNull(message);
        Track(Trailing(message) + (newline ? 1 : 0));
        Emit(message, newline, (ConsoleOutputOptions)(int)minimum, false);
    }
    public void WriteMessages(IEnumerable<string> messages, bool newline = false, ConsoleVerbosity minimum = ConsoleVerbosity.Normal)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var snapshot = messages.ToArray();
        Track(Trailing(string.Concat(snapshot.Select(message => message + NewLine))) + (newline ? 1 : 0));
        foreach (var message in snapshot) Emit(message, newline, (ConsoleOutputOptions)(int)minimum, false);
    }
    public void WriteLines(IEnumerable<string> messages, ConsoleVerbosity minimum = ConsoleVerbosity.Normal)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var snapshot = messages.ToArray();
        if (Verbosity >= minimum) Track(Trailing(string.Concat(snapshot.Select(message => message + NewLine))) + 1);
        foreach (var message in snapshot) Emit(message, true, (ConsoleOutputOptions)(int)minimum, true);
    }
    public void WriteLine(string message, ConsoleVerbosity minimum)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (Verbosity >= minimum) Track(Trailing(message) + 1);
        Emit(message, true, (ConsoleOutputOptions)(int)minimum, true);
    }
    public void WriteMessage(string message, bool newline, ConsoleOutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(message); Track(Trailing(message) + (newline ? 1 : 0)); Emit(message, newline, options, false);
    }
    public void WriteMessages(IEnumerable<string> messages, bool newline, ConsoleOutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(messages); var snapshot = messages.ToArray();
        Track(Trailing(string.Concat(snapshot.Select(message => message + NewLine))) + (newline ? 1 : 0));
        foreach (var message in snapshot) Emit(message, newline, options, false);
    }
    public void WriteLine(string message, ConsoleOutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(message); if ((int)Verbosity >= (int)options) Track(Trailing(message) + 1); Emit(message, true, options, true);
    }
    public void WriteLines(IEnumerable<string> messages, ConsoleOutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(messages); var snapshot = messages.ToArray();
        if ((int)Verbosity >= (int)options) Track(Trailing(string.Concat(snapshot.Select(message => message + NewLine))) + 1);
        foreach (var message in snapshot) Emit(message, true, options, true);
    }
    public void NewLines(int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Track(checked(newLinesWritten + count));
        // SymfonyStyle.newLine bypasses its own write hook, then buffers literal LF.
        Emit(string.Concat(Enumerable.Repeat(NewLine, count)), false, ConsoleOutputOptions.Normal, false, remember: false);
        AddQuestionHistory(string.Concat(Enumerable.Repeat("\n", count)));
    }
    public override void Write(string? value) => WriteMessage(value ?? "");
    public override void Write(char value) => WriteMessage(value.ToString());
    public override void Write(char[] buffer, int index, int count) => WriteMessage(new string(buffer, index, count));
    public override void WriteLine(string? value) => WriteLine(value ?? "", ConsoleOutputOptions.Normal);
    public override void WriteLine() => WriteLine("");
    public override void Flush() => output.Flush();
    public override Task FlushAsync() => output.FlushAsync();
    public override Task FlushAsync(CancellationToken cancellationToken) => output.FlushAsync(cancellationToken);
    public override Task WriteAsync(string? value) => WriteAsync((value ?? "").AsMemory());
    public override Task WriteAsync(char value) => WriteAsync(value.ToString().AsMemory());
    public override Task WriteAsync(char[] buffer, int index, int count) => WriteAsync(buffer.AsMemory(index, count));
    public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
        => WriteWithOptionsAsync(buffer, false, ConsoleOutputOptions.Normal, cancellationToken);
    public Task WriteWithOptionsAsync(ReadOnlyMemory<char> buffer, bool newline, ConsoleOutputOptions options, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var message = buffer.ToString();
        if (!newline || (int)Verbosity >= (int)options) Track(Trailing(message) + (newline ? 1 : 0));
        if (output is OutputStyle style) return WriteAndRememberAsync(style.WriteWithOptionsAsync(buffer, newline, options, cancellationToken), message, newline, options);
        if (!Visible(options)) return Task.CompletedTask;
        return WriteAndRememberAsync(WriteFormattedAsync(Format(message, options).AsMemory(), newline, cancellationToken), message, newline, options);
    }
    private async Task WriteAndRememberAsync(Task pending, string message, bool newline, ConsoleOutputOptions options)
    {
        await pending.ConfigureAwait(false); if (Visible(options)) RecordQuestionHistory(message, newline, options);
    }
    public override Task WriteLineAsync() => WriteLineAsync(ReadOnlyMemory<char>.Empty);
    public override Task WriteLineAsync(string? value) => WriteLineAsync((value ?? "").AsMemory());
    public override Task WriteLineAsync(char value) => WriteLineAsync(value.ToString().AsMemory());
    public override Task WriteLineAsync(char[] buffer, int index, int count) => WriteLineAsync(buffer.AsMemory(index, count));
    public override Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
        => WriteWithOptionsAsync(buffer, true, ConsoleOutputOptions.Normal, cancellationToken);

    private void Emit(string message, bool newline, ConsoleOutputOptions options, bool lineOperation, bool remember = true)
    {
        if (output is OutputStyle style)
        {
            if (lineOperation) style.WriteLine(message, options);
            else style.WriteMessage(message, newline, options);
        }
        else if (Visible(options))
        {
            WriteFormatted(Format(message, options), newline);
        }
        if (remember && Visible(options)) RecordQuestionHistory(message, newline, options);
    }
    private void RecordQuestionHistory(string message, bool newline, ConsoleOutputOptions options)
    {
        var text = ((int)options & 7) switch { 0 or 1 => historyFormatter.Format(message), 4 => new LaravelDotnet.Support.Stringable(historyFormatter.Format(message)).StripTags().ToString(), _ => message };
        AppendQuestionHistory(text + (newline ? NewLine : ""));
    }
    internal void AddQuestionHistory(string text)
    {
        if (Verbosity < ConsoleVerbosity.Normal) return;
        AppendQuestionHistory(text);
    }
    private void AppendQuestionHistory(string text)
    {
        var bytes = questionHistory.Concat(Encoding.UTF8.GetBytes(text)).ToArray(); var limit = NewLine == "\r\n" ? 4 : 2;
        questionHistory = bytes.Length <= limit ? bytes : bytes[^limit..];
    }
    internal string FetchQuestionHistory()
    {
        var text = Encoding.UTF8.GetString(questionHistory).Replace(NewLine, "\n", StringComparison.Ordinal); questionHistory = [];
        return text.Length <= 2 ? text : text[^2..];
    }
    internal void QuestionFinished() => newLinesWritten = checked(newLinesWritten + 1);
    /// <summary>Writes visible, formatted output to the non-owning sink.</summary>
    protected virtual void WriteFormatted(string message, bool newline)
    {
        if (output is IConsoleOutputSink sink) sink.WriteOutput(message, newline);
        else { output.Write(message); if (newline) output.Write(NewLine); }
    }
    protected virtual Task WriteFormattedAsync(ReadOnlyMemory<char> message, bool newline, CancellationToken cancellationToken)
    {
        if (output is IConsoleOutputSink sink) return sink.WriteOutputAsync(message, newline, cancellationToken);
        return newline ? output.WriteLineAsync(message, cancellationToken) : output.WriteAsync(message, cancellationToken);
    }
    private bool Visible(ConsoleOutputOptions options)
    {
        var minimum = (int)options & (16 | 32 | 64 | 128 | 256);
        return (int)Verbosity >= (minimum == 0 ? 32 : minimum);
    }
    private string Format(string message, ConsoleOutputOptions options) => ((int)options & 7) switch
    {
        0 or 1 => Formatter.Format(message),
        4 => new LaravelDotnet.Support.Stringable(Formatter.Format(message)).StripTags().ToString(),
        _ => message,
    };
    private sealed class RawWriter(OutputStyle owner) : TextWriter
    {
        public override Encoding Encoding => owner.Encoding;
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string NewLine { get => owner.NewLine; set => owner.NewLine = value; }
        public override void Write(string? value) => owner.WriteMessage(value ?? "", false, ConsoleOutputOptions.Raw);
        public override void Write(char value) => Write(value.ToString());
        public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));
        public override void WriteLine(string? value) => owner.WriteLine(value ?? "", ConsoleOutputOptions.Raw);
        public override void WriteLine() => WriteLine("");
        public override Task WriteAsync(string? value) => WriteAsync((value ?? "").AsMemory());
        public override Task WriteAsync(char value) => WriteAsync(value.ToString().AsMemory());
        public override Task WriteAsync(char[] buffer, int index, int count) => WriteAsync(buffer.AsMemory(index, count));
        public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default) => owner.WriteWithOptionsAsync(buffer, false, ConsoleOutputOptions.Raw, cancellationToken);
        public override Task WriteLineAsync() => WriteLineAsync(ReadOnlyMemory<char>.Empty);
        public override Task WriteLineAsync(string? value) => WriteLineAsync((value ?? "").AsMemory());
        public override Task WriteLineAsync(char value) => WriteLineAsync(value.ToString().AsMemory());
        public override Task WriteLineAsync(char[] buffer, int index, int count) => WriteLineAsync(buffer.AsMemory(index, count));
        public override Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default) => owner.WriteWithOptionsAsync(buffer, true, ConsoleOutputOptions.Raw, cancellationToken);
        public override void Flush() => owner.Flush();
        public override Task FlushAsync() => owner.FlushAsync();
        public override Task FlushAsync(CancellationToken cancellationToken) => owner.FlushAsync(cancellationToken);
    }
    private void Track(int count) { newLinesWritten = count; newLineWritten = count > 0; }
    private int Trailing(string message) => message.Length - message.TrimEnd(NewLine.ToCharArray()).Length;
}

internal interface IConsoleOutputSink
{
    void WriteOutput(string message, bool newline);
    Task WriteOutputAsync(ReadOnlyMemory<char> message, bool newline, CancellationToken cancellationToken);
}
