using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandOutputTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-message-helpers.json")));
        var index = 0; foreach(var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void MessageHelpersMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var buffer = new StringWriter { NewLine = row.GetProperty("newline").GetString()! };
        using var output = new OutputStyle(buffer) { Verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32() };
        output.Formatter = new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(), colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false);
        if(row.GetProperty("customWarning").GetBoolean()) output.Formatter.SetStyle("warning", new ConsoleFormatStyle("green", options: ["bold"], colorMode: ConsoleColorMode.Ansi4));
        var command = new Command(); command.SetOutput(output);
        var message = row.GetProperty("message").GetString()!; var minimum = (ConsoleVerbosity)row.GetProperty("minimum").GetInt32();
        switch(row.GetProperty("method").GetString())
        {
            case "line": command.Line(message, null, minimum); break;
            case "info": command.Info(message, minimum); break;
            case "comment": command.Comment(message, minimum); break;
            case "question": command.Question(message, minimum); break;
            case "error": command.Error(message, minimum); break;
            case "warn": command.Warn(message, minimum); break;
            case "alert": command.Alert(message, minimum); break;
        }
        Assert.Equal(row.GetProperty("output").GetString(), buffer.ToString());
        Assert.Equal(row.GetProperty("count").GetInt32(), output.NewLinesWritten);
        Assert.Equal(row.GetProperty("written").GetBoolean(), output.NewLineWritten);
        Assert.Equal(row.GetProperty("warning").GetBoolean(), output.Formatter.HasStyle("warning"));
    }
    [Fact]
    public void NewLineReturnsCommandAndMessageOverloadsRemainDelegateCompatible()
    {
        using var buffer = new StringWriter(); var command = new Command(); command.SetOutput(buffer);
        Assert.Same(command, command.NewLine(2)); Assert.Equal(Environment.NewLine + Environment.NewLine, buffer.ToString());
        foreach(Action<string> write in new Action<string>[] { command.Comment, command.Question, command.Error, command.Warn, command.Alert }) write("text");
        Assert.Contains("*     text     *", buffer.ToString());
        Assert.Throws<ArgumentOutOfRangeException>(() => command.NewLine(-1));
    }
}
