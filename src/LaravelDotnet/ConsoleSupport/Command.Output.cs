using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public partial class Command
{
    private ConsoleVerbosity messageVerbosity = ConsoleVerbosity.Normal;
    protected void SetVerbosity(ConsoleVerbosity level) => messageVerbosity = level;
    protected void SetVerbosity(string? level) => messageVerbosity = ParseVerbosity(level);
    protected virtual ConsoleVerbosity ParseVerbosity(string? level = null) => level switch
    {
        "v" => ConsoleVerbosity.Verbose, "vv" => ConsoleVerbosity.VeryVerbose, "vvv" => ConsoleVerbosity.Debug,
        "quiet" => ConsoleVerbosity.Quiet, "normal" => ConsoleVerbosity.Normal, _ => messageVerbosity,
    };
    public void Line(string message, string? style) => Line(message, style, ParseVerbosity());
    public void Line(string message, string? style, ConsoleVerbosity minimum) =>
        Line(string.IsNullOrEmpty(style) || style == "0" ? message : "<" + style + ">" + message + "</" + style + ">", minimum);
    public void Info(string message, string? verbosity) => Info(message, ParseVerbosity(verbosity));
    public void Comment(string message) => Comment(message, ParseVerbosity());
    public void Comment(string message, string? verbosity) => Comment(message, ParseVerbosity(verbosity));
    public void Comment(string message, ConsoleVerbosity minimum) => Line(message, "comment", minimum);
    public void Question(string message) => Question(message, ParseVerbosity());
    public void Question(string message, string? verbosity) => Question(message, ParseVerbosity(verbosity));
    public void Question(string message, ConsoleVerbosity minimum) => Line(message, "question", minimum);
    public void Error(string message) => Error(message, ParseVerbosity());
    public void Error(string message, string? verbosity) => Error(message, ParseVerbosity(verbosity));
    public void Error(string message, ConsoleVerbosity minimum) => Line(message, "error", minimum);
    public void Warn(string message) => Warn(message, ParseVerbosity());
    public void Warn(string message, string? verbosity) => Warn(message, ParseVerbosity(verbosity));
    public void Warn(string message, ConsoleVerbosity minimum)
    {
        if (!GetOutput().Formatter.HasStyle("warning")) GetOutput().Formatter.SetStyle("warning", new ConsoleFormatStyle("yellow"));
        Line(message, "warning", minimum);
    }
    public void Alert(string message) => Alert(message, ParseVerbosity());
    public void Alert(string message, string? verbosity) => Alert(message, ParseVerbosity(verbosity));
    public void Alert(string message, ConsoleVerbosity minimum)
    {
        var border = new string('*', checked(Str.Length(new Stringable(message).StripTags().ToString()) + 12));
        Comment(border, minimum); Comment("*     " + message + "     *", minimum); Comment(border, minimum); Comment("", minimum);
    }
    public Command NewLine(int count = 1) { GetOutput().NewLines(count); return this; }
}
