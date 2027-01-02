using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public partial class Command
{
    public void Line(string message, string? style, ConsoleVerbosity minimum = ConsoleVerbosity.Normal) =>
        Line(string.IsNullOrEmpty(style) || style == "0" ? message : "<" + style + ">" + message + "</" + style + ">", minimum);
    public void Comment(string message) => Comment(message, ConsoleVerbosity.Normal);
    public void Comment(string message, ConsoleVerbosity minimum) => Line(message, "comment", minimum);
    public void Question(string message) => Question(message, ConsoleVerbosity.Normal);
    public void Question(string message, ConsoleVerbosity minimum) => Line(message, "question", minimum);
    public void Error(string message) => Error(message, ConsoleVerbosity.Normal);
    public void Error(string message, ConsoleVerbosity minimum) => Line(message, "error", minimum);
    public void Warn(string message) => Warn(message, ConsoleVerbosity.Normal);
    public void Warn(string message, ConsoleVerbosity minimum)
    {
        if (!GetOutput().Formatter.HasStyle("warning")) GetOutput().Formatter.SetStyle("warning", new ConsoleFormatStyle("yellow"));
        Line(message, "warning", minimum);
    }
    public void Alert(string message) => Alert(message, ConsoleVerbosity.Normal);
    public void Alert(string message, ConsoleVerbosity minimum)
    {
        var border = new string('*', checked(Str.Length(new Stringable(message).StripTags().ToString()) + 12));
        Comment(border, minimum); Comment("*     " + message + "     *", minimum); Comment(border, minimum); Comment("", minimum);
    }
    public Command NewLine(int count = 1) { GetOutput().NewLines(count); return this; }
}
