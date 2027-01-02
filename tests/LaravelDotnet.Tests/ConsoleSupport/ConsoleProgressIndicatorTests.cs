using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

[Collection("Console progress")]
public sealed class ConsoleProgressIndicatorTests
{
    private sealed class Clock : TimeProvider
    {
        public long Milliseconds { get; set; } = 1000000;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Milliseconds);
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-progress-indicator.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void IndicatorFramesMatchPinnedHelperWithDeterministicTime(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; var clock = new Clock();
        using var stdout = new StringWriter { NewLine = row.GetProperty("newline").GetString()! }; using var stderr = new StringWriter { NewLine = stdout.NewLine };
        var decorated = row.GetProperty("decorated").GetBoolean(); var verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32();
        using var channel = new ConsoleOutput(stdout, stderr, verbosity, decorated, new ConsoleFormatter(colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false), () => 80);
        using var plain = new OutputStyle(stdout) { Verbosity = verbosity, Formatter = new ConsoleFormatter(decorated, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false) };
        var kind = row.GetProperty("kind").GetString(); var output = kind == "plain" ? plain : kind == "section" ? channel.Section() : channel;
        var values = row.GetProperty("values");
        var indicator = new ConsoleProgressIndicator(output, row.GetProperty("format").GetString(), row.GetProperty("interval").GetInt32(),
            values.ValueKind == JsonValueKind.Null ? null : values.EnumerateArray().Select(value => value.GetString()!).ToArray(),
            row.GetProperty("finished").GetString(), clock, () => 16777216);
        foreach (var frame in row.GetProperty("frames").EnumerateArray())
        {
            var step = frame.GetProperty("step"); string? error = null;
            try
            {
                switch (step[0].GetString())
                {
                    case "set": indicator.SetMessage(step[1].GetString()); break;
                    case "time": clock.Milliseconds = 1000000 + step[1].GetInt32(); break;
                    case "advance": indicator.Advance(); break;
                    case "start": indicator.Start(step[1].GetString()!); break;
                    case "finish": indicator.Finish(step[1].GetString()!, step.GetArrayLength() == 3 ? step[2].GetString() : null); break;
                }
            }
            catch (InvalidOperationException failure) { error = failure.Message; }
            Assert.Equal(frame.GetProperty("error").GetString(), error);
            Assert.Equal(frame.GetProperty("out").GetString(), stdout.ToString()); Assert.Equal(frame.GetProperty("err").GetString(), stderr.ToString());
            stdout.GetStringBuilder().Clear(); stderr.GetStringBuilder().Clear();
        }
        Assert.False(indicator.IsStarted); Assert.True(indicator.IsFinished);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void InvalidIndicatorValuesKeepNativeError(int count)
    {
        var failure = Assert.Throws<ArgumentException>(() => new ConsoleProgressIndicator(TextWriter.Null, indicatorValues: Enumerable.Repeat("a", count)));
        Assert.Equal("Must have at least 2 indicator value characters.", failure.Message);
    }

    [Fact]
    public void MultipleSectionsRetainFinishedMessagesWithoutRawLineClears()
    {
        using var buffer = new StringWriter { NewLine = "\n" }; using var output = new OutputStyle(buffer) { Decorated = true };
        var sections = new ConsoleSections(output, () => 80); var clock = new Clock();
        var first = new ConsoleProgressIndicator(sections.CreateSection(), timeProvider: clock);
        var second = new ConsoleProgressIndicator(sections.CreateSection(), timeProvider: clock);
        first.Start("Project 1..."); second.Start("Project 2..."); clock.Milliseconds += 101;
        first.Advance(); second.Advance(); first.Finish("Project 1 Done."); second.Finish("Project 2 Done.");
        var rendered = buffer.ToString(); Assert.DoesNotContain("\r\u001b[2K", rendered); Assert.Contains("Project 1 Done.", rendered); Assert.Contains("Project 2 Done.", rendered);
        Assert.EndsWith(" ✔ Project 2 Done.\n", rendered);
    }

    [Fact]
    public void PlaceholderOverridesAreLiveAndPreserveCallerOwnedOutput()
    {
        using var buffer = new StringWriter { NewLine = "\n" };
        var original = ConsoleProgressIndicator.GetPlaceholderFormatterDefinition("message")!;
        try
        {
            ConsoleProgressIndicator.SetPlaceholderFormatterDefinition("message", _ => "custom");
            var indicator = new ConsoleProgressIndicator(buffer); indicator.Start("ignored");
            ConsoleProgressIndicator.SetPlaceholderFormatterDefinition("message", _ => null); indicator.Finish("ignored");
            buffer.Write("open"); Assert.Equal(" custom\n \n\nopen", buffer.ToString());
            Assert.Null(ConsoleProgressIndicator.GetPlaceholderFormatterDefinition("unknown")); Assert.Null(ConsoleProgressIndicator.GetFormatDefinition("debug"));
        }
        finally { ConsoleProgressIndicator.SetPlaceholderFormatterDefinition("message", original); }
    }
}
