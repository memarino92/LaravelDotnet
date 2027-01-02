using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleErrorStyleTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-error-style.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }

    [Theory, MemberData(nameof(Cases))]
    public void ErrorStyleMatchesPinnedChannelSelectionAndFreshSpacing(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var stdout = new StringWriter { NewLine = row.GetProperty("newline").GetString()! }; using var stderr = new StringWriter { NewLine = stdout.NewLine };
        var decorated = row.GetProperty("decorated").GetBoolean(); var verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(); var kind = row.GetProperty("kind").GetString();
        using var channel = new ConsoleOutput(stdout, stderr, verbosity, decorated, new ConsoleFormatter(colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false), () => 80);
        channel.ErrorOutput.Verbosity = ConsoleVerbosity.Verbose; channel.ErrorOutput.Decorated = !decorated;
        using var inner = new OutputStyle(channel, () => 80);
        using var parent = new OutputStyle(kind == "plain" ? stdout : kind == "nested" ? inner : channel, () => 80);
        if (kind == "plain") { parent.Verbosity = verbosity; parent.Formatter = new ConsoleFormatter(decorated, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false); }
        parent.Write("prefix"); using var error = parent.GetErrorStyle(); using var second = parent.GetErrorStyle();
        Assert.NotSame(parent, error); Assert.NotSame(error, second);
        foreach (var style in new[] { error, second })
        {
            switch (row.GetProperty("operation").GetString())
            {
                case "write": style.Write("<info>diagnostic</info>"); break;
                case "text": style.Text("diagnostic"); break;
                case "error": style.Error("diagnostic"); break;
                case "table": style.Table(new[] { "Name" }, new[] { new[] { "diagnostic" } }); break;
            }
        }
        parent.Text("after"); error.Verbosity = ConsoleVerbosity.Debug; error.Decorated = false;
        second.WriteLine("<info>debug</info>", ConsoleVerbosity.Debug); parent.WriteLine("<info>normal</info>");
        Assert.Equal(row.GetProperty("out").GetString(), stdout.ToString()); Assert.Equal(row.GetProperty("err").GetString(), stderr.ToString());
        Assert.Equal(row.GetProperty("parentVerbosity").GetInt32(), (int)parent.Verbosity); Assert.Equal(row.GetProperty("parentDecorated").GetBoolean(), parent.Decorated);
        Assert.Equal(row.GetProperty("errorVerbosity").GetInt32(), (int)second.Verbosity); Assert.Equal(row.GetProperty("errorDecorated").GetBoolean(), second.Decorated);
    }

    [Fact]
    public void ConsoleConvenienceSelectsCurrentErrorChannelAndLeavesWritersOpen()
    {
        using var stdout = new StringWriter(); using var original = new StringWriter(); using var replacement = new StringWriter();
        using var channel = new ConsoleOutput(stdout, original, decorated: false);
        using var first = channel.GetErrorStyle();
        channel.ErrorOutput = new OutputStyle(replacement);
        using (var second = channel.GetErrorStyle()) second.Write("second");
        first.Write("first"); first.Dispose();
        original.Write(" open"); replacement.Write(" open"); channel.Write("normal");
        Assert.Equal("first open", original.ToString()); Assert.Equal("second open", replacement.ToString()); Assert.Equal("normal", stdout.ToString());
    }

    [Fact]
    public void PlainWriterFallbackSharesLiveFormatterAndVerbosity()
    {
        using var buffer = new StringWriter(); using var parent = new OutputStyle(buffer); using var error = parent.GetErrorStyle();
        var formatter = new ConsoleFormatter(false); error.Formatter = formatter;
        Assert.Same(formatter, parent.Formatter); parent.Verbosity = ConsoleVerbosity.Quiet; error.Write("hidden");
        error.Verbosity = ConsoleVerbosity.Normal; parent.Write("visible"); Assert.Equal("visible", buffer.ToString());
    }
}
