using System.Text;
using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleStyledMessageTests
{
    [Fact]
    public void TypedNullsFailBeforeWritingAndKeepTheWriterOpen()
    {
        using var buffer = new StringWriter(); using var output = new OutputStyle(buffer, () => 80);
        Assert.Throws<ArgumentNullException>(() => output.Block((string)null!));
        Assert.Throws<ArgumentNullException>(() => output.OutlineBlock(new[] { "first", null! }));
        Assert.Throws<ArgumentNullException>(() => output.Text((IEnumerable<string>)null!));
        Assert.Throws<ArgumentNullException>(() => output.Listing(new[] { (string)null! }));
        Assert.Equal("", buffer.ToString()); buffer.Write("open");
    }

    [Fact]
    public void StyledWidthIsCapturedOnceAndTheWriterRemainsCallerOwned()
    {
        using var buffer = new StringWriter { NewLine = "\n" }; var width = 20; var calls = 0;
        using (var output = new OutputStyle(buffer, () => { calls++; return width; }, windowsPlatform: false))
        {
            width = 100; output.Block("first"); output.Block("second");
            Assert.Equal(1, calls);
        }
        var lines = buffer.ToString().Split('\n').Where(line => line.Length > 0);
        Assert.All(lines, line => Assert.Equal(20, ConsoleHelper.Width(line))); buffer.Write("open");
    }

    [Fact]
    public async Task StyledMessagesAndQuestionsShareSpacingHistory()
    {
        using var buffer = new StringWriter { NewLine = "\n" }; using var input = new StringReader("Ada\n");
        using var output = new OutputStyle(buffer, () => 40, windowsPlatform: false);
        output.Text("before");
        var components = new ConsoleComponents(output, () => 40) { Input = input };
        Assert.Equal("Ada", await components.AskAsync("Name")); output.Text("after");
        Assert.Equal(" before\n\n  Name:\n❯ \n after\n", buffer.ToString());
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-styled-messages.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static string Text(JsonElement item) => Encoding.UTF8.GetString(Convert.FromBase64String(item.GetString()!));
    private static string? NullableText(JsonElement item) => item.ValueKind == JsonValueKind.Null ? null : Text(item);
    private static string[] Messages(JsonElement item) => item.ValueKind == JsonValueKind.Array ? item.EnumerateArray().Select(Text).ToArray() : [Text(item)];

    [Theory, MemberData(nameof(Cases))]
    public void MessagesMatchThePinnedLaravelOutputStyle(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var buffer = new StringWriter { NewLine = row.GetProperty("newline").GetString()! };
        using var output = new OutputStyle(buffer, () => row.GetProperty("width").GetInt32(), row.GetProperty("windows").GetBoolean())
        { Verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(), Formatter = new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(), colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false) };
        foreach (var step in row.GetProperty("steps").EnumerateArray())
        {
            var args = step.GetProperty("arguments").EnumerateArray().ToArray();
            var operation = step.GetProperty("operation").GetString();
            if (operation == "setVerbosity") { output.Verbosity = (ConsoleVerbosity)args[0].GetInt32(); continue; }
            var messages = Messages(args[0]);
            switch (operation)
            {
                case "title": output.Title(messages[0]); break;
                case "section": output.Section(messages[0]); break;
                case "text": output.Text(messages); break;
                case "listing": output.Listing(messages); break;
                case "comment": output.Comment(messages); break;
                case "success": output.Success(messages); break;
                case "error": output.Error(messages); break;
                case "warning": output.Warning(messages); break;
                case "note": output.Note(messages); break;
                case "info": output.Info(messages); break;
                case "caution": output.Caution(messages); break;
                case "outlineSuccess": output.OutlineSuccess(messages); break;
                case "outlineError": output.OutlineError(messages); break;
                case "outlineWarning": output.OutlineWarning(messages); break;
                case "outlineNote": output.OutlineNote(messages); break;
                case "outlineInfo": output.OutlineInfo(messages); break;
                case "outlineCaution": output.OutlineCaution(messages); break;
                case "block": output.Block(messages, NullableText(args[1]), NullableText(args[2]), Text(args[3]), args[4].GetBoolean(), args[5].GetBoolean()); break;
                case "outlineBlock": output.OutlineBlock(messages, NullableText(args[1]), NullableText(args[2]), args[3].GetBoolean(), args[4].GetBoolean()); break;
                case "write": output.Write(messages[0]); break;
                default: throw new InvalidOperationException(operation);
            }
        }
        Assert.Equal(Encoding.UTF8.GetString(Convert.FromBase64String(row.GetProperty("output").GetString()!)), buffer.ToString());
        Assert.Equal(row.GetProperty("count").GetInt32(), output.NewLinesWritten);
        Assert.Equal(row.GetProperty("written").GetBoolean(), output.NewLineWritten);
    }
}
