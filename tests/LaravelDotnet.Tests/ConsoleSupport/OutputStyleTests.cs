using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class OutputStyleTests
{
    // Direct ports of all five original tests/Console/OutputStyleTest.php methods.
    [Fact]
    public void DetectsNewLine()
    {
        using var buffer = new StringWriter(); using var style = new OutputStyle(buffer);
        Assert.False(style.NewLineWritten); style.NewLines(); Assert.True(style.NewLineWritten);
    }
    [Fact]
    public void DetectsNewLineOnUnderlyingOutput()
    {
        using var buffer = new StringWriter(); using var inner = new OutputStyle(buffer); using var style = new OutputStyle(inner);
        inner.NewLines(); Assert.True(style.NewLineWritten);
    }
    [Fact]
    public void DetectsNewLineOnWrite()
    {
        using var buffer = new StringWriter(); using var style = new OutputStyle(buffer);
        style.WriteMessage("Foo"); Assert.False(style.NewLineWritten);
        style.WriteMessage("Foo", true); Assert.True(style.NewLineWritten);
    }
    [Fact]
    public void DetectsNewLineOnWriteln()
    {
        using var buffer = new StringWriter(); using var style = new OutputStyle(buffer);
        style.WriteLine("Foo"); Assert.True(style.NewLineWritten);
    }
    [Fact]
    public void DetectsNewLineOnlyOnOutput()
    {
        using var buffer = new StringWriter(); using var style = new OutputStyle(buffer) { Verbosity = ConsoleVerbosity.Normal };
        style.WriteLine("Foo", ConsoleVerbosity.Verbose); Assert.False(style.NewLineWritten);
        style.Verbosity = ConsoleVerbosity.Verbose; style.WriteLine("Foo", ConsoleVerbosity.Verbose); Assert.True(style.NewLineWritten);
    }
    [Fact]
    public async Task TextWriterOverloadsAndAsyncCallsShareTracking()
    {
        using var buffer = new StringWriter(); using var style = new OutputStyle(buffer);
        style.Write(['a', 'b'], 0, 2); Assert.False(style.NewLineWritten);
        await style.WriteLineAsync("async"); Assert.True(style.NewLineWritten);
        Assert.Equal("abasync" + Environment.NewLine, buffer.ToString());
        Assert.Throws<ArgumentOutOfRangeException>(() => style.NewLines(-1)); Assert.Equal(1, style.NewLinesWritten);
    }
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-output-style.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void NewlineStateAndVerbosityMatchLaravel(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var buffer = new StringWriter { NewLine = row.GetProperty("newline").GetString()! };
        using var inner = new OutputStyle(buffer) { Verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32() };
        using var style = new OutputStyle(row.GetProperty("nested").GetBoolean() ? inner : buffer) { Verbosity = inner.Verbosity };
        var target = row.GetProperty("nested").GetBoolean() ? style : inner;
        void State(int index)
        {
            var expected = row.GetProperty("states")[index];
            Assert.Equal(expected.GetProperty("count").GetInt32(), target.NewLinesWritten);
            Assert.Equal(expected.GetProperty("written").GetBoolean(), target.NewLineWritten);
            Assert.Equal(expected.GetProperty("quiet").GetBoolean(), target.IsQuiet);
            Assert.Equal(expected.GetProperty("verbose").GetBoolean(), target.IsVerbose);
            Assert.Equal(expected.GetProperty("veryVerbose").GetBoolean(), target.IsVeryVerbose);
            Assert.Equal(expected.GetProperty("debug").GetBoolean(), target.IsDebug);
        }
        State(0);
        var message = row.GetProperty("message").GetString()!;
        var minimum = (ConsoleVerbosity)row.GetProperty("minimum").GetInt32();
        switch (row.GetProperty("operation").GetString())
        {
            case "write": target.WriteMessage(message, minimum: minimum); break;
            case "writeln": target.WriteLine(message, minimum); break;
            case "newLine": target.NewLines(2); break;
            case "iterable-write": target.WriteMessages(["A", message], true, minimum); break;
            case "iterable-writeln": target.WriteLines(["A", message], minimum); break;
            case "underlying": inner.WriteLine(message, minimum); break;
        }
        State(1); target.Verbosity = ConsoleVerbosity.Verbose; target.WriteLine("tail", ConsoleVerbosity.Verbose); State(2);
        var expectedOutput = row.GetProperty("output").GetString()!;
        var actual = buffer.ToString();
        Assert.Equal(expectedOutput, actual);
    }
    [Fact]
    public void DisposingStyleLeavesExternalWriterOpen()
    {
        using var buffer = new StringWriter();
        using (var style = new OutputStyle(buffer)) style.Write("first");
        buffer.Write("second"); Assert.Equal("firstsecond", buffer.ToString());
    }
}
