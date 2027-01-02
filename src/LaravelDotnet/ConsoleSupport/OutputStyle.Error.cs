namespace LaravelDotnet.ConsoleSupport;

public partial class OutputStyle
{
    /// <summary>Creates a fresh non-owning style over stderr, or the current output when no error channel exists.</summary>
    public OutputStyle GetErrorStyle()
    {
        var channel = output as ConsoleOutput ?? this as ConsoleOutput;
        return new OutputStyle(channel is not null ? channel.ErrorOutput : output is OutputStyle ? output : new StyleHelperOutput(this), terminalWidth);
    }
}
