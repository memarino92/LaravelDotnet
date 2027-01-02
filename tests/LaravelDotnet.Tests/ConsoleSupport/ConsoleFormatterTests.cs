using System.IO.Compression;
using System.Text;
using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleFormatterTests
{
    public static IEnumerable<object[]> Cases() => Rows("cases").Select((row, index) => new object[] { index, row[0] });
    public static IEnumerable<object[]> Programs() => Rows("programs");
    private static IEnumerable<object[]> Rows(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-formatter.json")));
        foreach (var row in fixture.RootElement.GetProperty(name).EnumerateArray()) yield return [row.GetRawText()];
    }
    private static string? Text(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind == JsonValueKind.String) return value.GetString();
        using var source = new MemoryStream(Convert.FromBase64String(value.GetProperty("gzip").GetString()!));
        using var gzip = new GZipStream(source, CompressionMode.Decompress); using var reader = new StreamReader(gzip, Encoding.UTF8); return reader.ReadToEnd();
    }
    [Theory, MemberData(nameof(Cases))]
    public void MarkupAndWrappingMatchNative(int index, string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var formatter = new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(), colorMode: Enum.Parse<ConsoleColorMode>(row.GetProperty("mode").GetString()!), supportsHyperlinks: row.GetProperty("links").GetBoolean());
        string? result = null; var error = Record.Exception(() => result = formatter.FormatAndWrap(Text(row.GetProperty("message")), row.GetProperty("width").GetInt32()));
        Assert.True(row.GetProperty("error").GetString() == error?.Message, $"Case {index}: {reference}\nActual error: {error}");
        Assert.Equal(Text(row.GetProperty("output")), result);
    }
    [Theory, MemberData(nameof(Programs))]
    public void MutableNamedStylesOpenStacksAndCloneProgramsMatchNative(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var formatter = new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(), colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false);
        var style = new ConsoleFormatStyle("blue", supportsHyperlinks: false); ConsoleFormatter? clone = null;
        foreach (var step in row.GetProperty("steps").EnumerateArray())
        {
            var value = step.GetProperty("value").GetString()!; string? result = null;
            var error = Record.Exception(() =>
            {
                switch (step.GetProperty("operation").GetString())
                {
                    case "set": formatter.SetStyle(value, style); break;
                    case "foreground": style.SetForeground(value); break;
                    case "format": result = formatter.Format(value); break;
                    case "clone": clone = formatter.Clone(); break;
                    case "clone-format": result = clone!.Format(value); break;
                    case "get": formatter.GetStyle(value); break;
                    case "reset": formatter.StyleStack.Reset(); break;
                }
            });
            Assert.Equal(step.GetProperty("error").GetString(), error?.Message); Assert.Equal(step.GetProperty("output").GetString(), result);
        }
    }
    [Fact]
    public void EscapingCustomStringValuesStyleLookupAndClonesPreserveThePublicContract()
    {
        var formatter = new ConsoleFormatter(true, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false);
        Assert.True(formatter.HasStyle("ERROR")); Assert.False(formatter.HasStyle("absent")); Assert.Equal("Undefined style: \"absent\".", Assert.Throws<ArgumentException>(() => formatter.GetStyle("absent")).Message);
        Assert.Equal("\u001b[32mvalue\u001b[39m", formatter.Format(new MarkupValue()));
        foreach (var text in new[] { "<info>x</info>", "foo \\<bar", "foo \\>bar", "trailing\\", "double\\\\" }) Assert.Equal(text, formatter.Format(ConsoleFormatter.Escape(text)));
        var custom = new ConsoleFormatStyle("blue"); formatter.SetStyle("Custom", custom); var clone = formatter.Clone();
        custom.SetForeground("red"); Assert.Equal("\u001b[34mx\u001b[39m", clone.Format("<custom>x</>")); Assert.Equal("\u001b[31mx\u001b[39m", formatter.Format("<CUSTOM>x</>"));
        Assert.Equal("", formatter.Format((string?)null));
        Assert.Equal("1", formatter.Format((object)true)); Assert.Equal("", formatter.Format((object)false)); Assert.Equal("12", formatter.Format((object)12));
        Assert.Throws<ArgumentException>(() => formatter.Format((object)new[] { "x" }));
    }
    private sealed class MarkupValue { public override string ToString() => "<info>value</info>"; }
    [Fact] public void OriginalStyleStackPush()
    {
        var stack = new ConsoleStyleStack(); var first = new ConsoleFormatStyle("white", "black"); var second = new ConsoleFormatStyle("yellow", "blue");
        stack.Push(first); stack.Push(second); Assert.Same(second, stack.Current); var third = new ConsoleFormatStyle("green", "red"); stack.Push(third); Assert.Same(third, stack.Current);
    }
    [Fact] public void OriginalStyleStackPop()
    {
        var stack = new ConsoleStyleStack(); var first = new ConsoleFormatStyle("white", "black"); var second = new ConsoleFormatStyle("yellow", "blue");
        stack.Push(first); stack.Push(second); Assert.Same(second, stack.Pop()); Assert.Same(first, stack.Pop());
    }
    [Fact] public void OriginalStyleStackPopEmpty() => Assert.Equal("text", new ConsoleStyleStack().Pop().Apply("text"));
    [Fact] public void OriginalStyleStackPopNotLast()
    {
        var stack = new ConsoleStyleStack(); var first = new ConsoleFormatStyle("white", "black"); var second = new ConsoleFormatStyle("yellow", "blue");
        stack.Push(first); stack.Push(second); stack.Push(new ConsoleFormatStyle("green", "red")); Assert.Same(second, stack.Pop(second)); Assert.Same(first, stack.Pop());
    }
    [Fact] public void OriginalStyleStackInvalidPop()
    {
        var stack = new ConsoleStyleStack(); stack.Push(new ConsoleFormatStyle("white", "black"));
        Assert.Equal("Incorrectly nested style tag found.", Assert.Throws<ArgumentException>(() => stack.Pop(new ConsoleFormatStyle("yellow", "blue"))).Message);
    }
}
