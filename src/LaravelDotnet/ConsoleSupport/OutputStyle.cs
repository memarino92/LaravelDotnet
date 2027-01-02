using System.Text;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Console output thresholds shared by nested output styles.</summary>
public enum ConsoleVerbosity { Silent = 8, Quiet = 16, Normal = 32, Verbose = 64, VeryVerbose = 128, Debug = 256 }

/// <summary>A non-owning text writer with Laravel newline tracking and verbosity filtering.</summary>
public sealed class OutputStyle : TextWriter
{
    private readonly TextWriter output;
    private ConsoleVerbosity verbosity = ConsoleVerbosity.Normal;
    private int newLinesWritten = 1;
    private bool newLineWritten;

    public OutputStyle(TextWriter output) => this.output = output ?? throw new ArgumentNullException(nameof(output));
    public TextWriter GetOutput() => output;
    public override Encoding Encoding => output.Encoding;
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string NewLine { get => output.NewLine; set => output.NewLine = value; }
    public ConsoleVerbosity Verbosity
    {
        get => ReferenceEquals(output, TextWriter.Null) ? ConsoleVerbosity.Silent : output is OutputStyle style ? style.Verbosity : verbosity;
        set { if (ReferenceEquals(output, TextWriter.Null)) return; if (output is OutputStyle style) style.Verbosity = value; else verbosity = value; }
    }
    public bool IsSilent => Verbosity == ConsoleVerbosity.Silent;
    public bool IsQuiet => Verbosity == ConsoleVerbosity.Quiet;
    public bool IsVerbose => Verbosity >= ConsoleVerbosity.Verbose;
    public bool IsVeryVerbose => Verbosity >= ConsoleVerbosity.VeryVerbose;
    public bool IsDebug => Verbosity >= ConsoleVerbosity.Debug;
    public int NewLinesWritten => output is OutputStyle style ? style.NewLinesWritten : newLinesWritten;
    public bool NewLineWritten => newLineWritten || output is OutputStyle { NewLineWritten: true };

    public void WriteMessage(string message, bool newline = false, ConsoleVerbosity minimum = ConsoleVerbosity.Normal)
    {
        ArgumentNullException.ThrowIfNull(message);
        Track(Trailing(message) + (newline ? 1 : 0));
        Emit(message, newline, minimum, false);
    }
    public void WriteMessages(IEnumerable<string> messages, bool newline = false, ConsoleVerbosity minimum = ConsoleVerbosity.Normal)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var snapshot = messages.ToArray();
        Track(Trailing(string.Concat(snapshot.Select(message => message + NewLine))) + (newline ? 1 : 0));
        foreach (var message in snapshot) Emit(message, newline, minimum, false);
    }
    public void WriteLines(IEnumerable<string> messages, ConsoleVerbosity minimum = ConsoleVerbosity.Normal)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var snapshot = messages.ToArray();
        if (Verbosity >= minimum) Track(Trailing(string.Concat(snapshot.Select(message => message + NewLine))) + 1);
        foreach (var message in snapshot) Emit(message, true, minimum, true);
    }
    public void WriteLine(string message, ConsoleVerbosity minimum)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (Verbosity >= minimum) Track(Trailing(message) + 1);
        Emit(message, true, minimum, true);
    }
    public void NewLines(int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Track(checked(newLinesWritten + count));
        Emit(string.Concat(Enumerable.Repeat(NewLine, count)), false, ConsoleVerbosity.Normal, false);
    }
    public override void Write(string? value) => WriteMessage(value ?? "");
    public override void Write(char value) => WriteMessage(value.ToString());
    public override void Write(char[] buffer, int index, int count) => WriteMessage(new string(buffer, index, count));
    public override void WriteLine(string? value) => WriteLine(value ?? "", ConsoleVerbosity.Normal);
    public override void WriteLine() => WriteLine("");
    public override void Flush() => output.Flush();
    public override Task FlushAsync() => output.FlushAsync();
    public override Task FlushAsync(CancellationToken cancellationToken) => output.FlushAsync(cancellationToken);
    public override Task WriteAsync(string? value) => WriteAsync((value ?? "").AsMemory());
    public override Task WriteAsync(char value) => WriteAsync(value.ToString().AsMemory());
    public override Task WriteAsync(char[] buffer, int index, int count) => WriteAsync(buffer.AsMemory(index, count));
    public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Track(Trailing(buffer.ToString()));
        return Verbosity >= ConsoleVerbosity.Normal ? output.WriteAsync(buffer, cancellationToken) : Task.CompletedTask;
    }
    public override Task WriteLineAsync() => WriteLineAsync(ReadOnlyMemory<char>.Empty);
    public override Task WriteLineAsync(string? value) => WriteLineAsync((value ?? "").AsMemory());
    public override Task WriteLineAsync(char value) => WriteLineAsync(value.ToString().AsMemory());
    public override Task WriteLineAsync(char[] buffer, int index, int count) => WriteLineAsync(buffer.AsMemory(index, count));
    public override Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Verbosity < ConsoleVerbosity.Normal) return Task.CompletedTask;
        Track(Trailing(buffer.ToString()) + 1);
        return output.WriteLineAsync(buffer, cancellationToken);
    }

    private void Emit(string message, bool newline, ConsoleVerbosity minimum, bool lineOperation)
    {
        if (output is OutputStyle style)
        {
            if (lineOperation) style.WriteLine(message, minimum);
            else style.WriteMessage(message, newline, minimum);
        }
        else if (Verbosity >= minimum)
        {
            output.Write(message);
            if (newline) output.Write(NewLine);
        }
    }
    private void Track(int count) { newLinesWritten = count; newLineWritten = count > 0; }
    private int Trailing(string message) => message.Length - message.TrimEnd(NewLine.ToCharArray()).Length;
}
