using System.Text;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Supplies rendered console output and clears the retained capture.</summary>
public interface IConsoleOutputBuffer { string Fetch(); }

/// <summary>Independent standard and error channels over caller-owned writers.</summary>
public class ConsoleOutput : OutputStyle
{
    private OutputStyle errorOutput;
    private readonly ConsoleSections sections;

    public ConsoleOutput(TextWriter? output = null, TextWriter? error = null,
        ConsoleVerbosity verbosity = ConsoleVerbosity.Normal, bool? decorated = null,
        ConsoleFormatter? formatter = null, Func<int>? terminalWidth = null)
        : base(new ChannelWriter(output ?? Console.Out))
    {
        base.Formatter = formatter ?? new ConsoleFormatter();
        base.Decorated = decorated ?? (ReferenceEquals(output ?? Console.Out,Console.Out) && !Console.IsOutputRedirected);
        base.Verbosity = verbosity;
        errorOutput = new OutputStyle(new ChannelWriter(error ?? Console.Error)) { Formatter = formatter?.Clone() ?? new ConsoleFormatter(), Verbosity = verbosity };
        errorOutput.Decorated = decorated ?? (ReferenceEquals(error ?? Console.Error,Console.Error) && !Console.IsErrorRedirected);
        sections = new ConsoleSections(this,terminalWidth);
    }

    public OutputStyle ErrorOutput { get => errorOutput; set => errorOutput = value ?? throw new ArgumentNullException(nameof(value)); }
    public ConsoleSectionOutput Section() => sections.CreateSection();
    public override ConsoleFormatter Formatter
    {
        get => base.Formatter;
        set { base.Formatter = value; if(errorOutput is not null) errorOutput.Formatter = value; }
    }
    public override bool Decorated
    {
        get => base.Decorated;
        set { base.Decorated = value; if(errorOutput is not null) errorOutput.Decorated = value; }
    }
    public override ConsoleVerbosity Verbosity
    {
        get => base.Verbosity;
        set { base.Verbosity = value; if(errorOutput is not null) errorOutput.Verbosity = value; }
    }
    private sealed class ChannelWriter(TextWriter writer) : TextWriter
    {
        private readonly TextWriter sink = Raw(writer);
        public override Encoding Encoding => sink.Encoding;
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string NewLine { get => sink.NewLine; set => sink.NewLine = value; }
        public override void Write(char value) => sink.Write(value);
        public override void Write(string? value) => sink.Write(value);
        public override void Write(char[] buffer,int index,int count) => sink.Write(buffer,index,count);
        public override void WriteLine(string? value) => sink.WriteLine(value);
        public override Task WriteAsync(ReadOnlyMemory<char> value,CancellationToken cancellationToken=default) => sink.WriteAsync(value,cancellationToken);
        public override Task WriteLineAsync(ReadOnlyMemory<char> value,CancellationToken cancellationToken=default) => sink.WriteLineAsync(value,cancellationToken);
        public override void Flush() => sink.Flush();
        public override Task FlushAsync() => sink.FlushAsync();
        public override Task FlushAsync(CancellationToken cancellationToken) => sink.FlushAsync(cancellationToken);
    }
}

/// <summary>In-memory console output; fetching clears its rendered contents.</summary>
public sealed class BufferedOutput : OutputStyle, IConsoleOutputBuffer
{
    private readonly StringWriter buffer;
    public BufferedOutput(ConsoleVerbosity verbosity = ConsoleVerbosity.Normal, bool decorated = false, ConsoleFormatter? formatter = null)
        : this(new StringWriter(),verbosity,decorated,formatter) { }
    private BufferedOutput(StringWriter buffer, ConsoleVerbosity verbosity, bool decorated, ConsoleFormatter? formatter) : base(buffer)
    {
        this.buffer = buffer; Formatter = formatter ?? new ConsoleFormatter(); Decorated = decorated; Verbosity = verbosity;
    }
    public string Fetch() { var text = buffer.ToString(); buffer.GetStringBuilder().Clear(); return text; }
}

/// <summary>Captures rendered standard output while continuing to write it to the standard channel.</summary>
public sealed class BufferedConsoleOutput : ConsoleOutput, IConsoleOutputBuffer
{
    private readonly StringBuilder buffer = new();
    public BufferedConsoleOutput(TextWriter? output = null, TextWriter? error = null,
        ConsoleVerbosity verbosity = ConsoleVerbosity.Normal, bool? decorated = null,
        ConsoleFormatter? formatter = null, Func<int>? terminalWidth = null)
        : base(output,error,verbosity,decorated,formatter,terminalWidth) { }
    public string Fetch() { var text = buffer.ToString(); buffer.Clear(); return text; }
    protected override void WriteFormatted(string message, bool newline)
    {
        buffer.Append(message); if(newline) buffer.Append(NewLine); base.WriteFormatted(message,newline);
    }
    protected override Task WriteFormattedAsync(ReadOnlyMemory<char> message, bool newline, CancellationToken cancellationToken)
    {
        buffer.Append(message.Span); if(newline) buffer.Append(NewLine); return base.WriteFormattedAsync(message,newline,cancellationToken);
    }
}
