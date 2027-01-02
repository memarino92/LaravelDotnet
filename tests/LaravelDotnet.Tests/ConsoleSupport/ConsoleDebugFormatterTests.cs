using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleDebugFormatterTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-debug-formatter.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void SessionTranscriptsMatchPinnedDebugFormatter(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var helper = new ConsoleDebugFormatter();
        foreach (var frame in document.RootElement.GetProperty("frames").EnumerateArray())
        {
            var step = frame.GetProperty("step"); var count = step.GetArrayLength(); var id = step[1].GetString()!; var text = step[2].GetString()!;
            var markup = step[0].GetString() switch
            {
                "start" => helper.Start(id, text, count == 4 ? step[3].GetString()! : "RUN"),
                "progress" => helper.Progress(id, text, count >= 4 && step[3].GetBoolean(), count >= 5 ? step[4].GetString()! : "OUT", count >= 6 ? step[5].GetString()! : "ERR"),
                "stop" => helper.Stop(id, text, step[3].GetBoolean(), count == 5 ? step[4].GetString()! : "RES"),
                _ => throw new InvalidOperationException("Unexpected debug formatting operation."),
            };
            Assert.Equal(frame.GetProperty("markup").GetString(), markup);
            Assert.Equal(frame.GetProperty("plain").GetString(), new ConsoleFormatter(false, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false).Format(markup));
            Assert.Equal(frame.GetProperty("decorated").GetString(), new ConsoleFormatter(true, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false).Format(markup));
        }
    }
    [Fact]
    public void UnstartedSessionsFailWithoutChangingColorAllocation()
    {
        var helper = new ConsoleDebugFormatter();
        Assert.Equal("Debug formatting session \"missing\" has not been started.", Assert.Throws<InvalidOperationException>(() => helper.Progress("missing", "output")).Message);
        Assert.Throws<InvalidOperationException>(() => helper.Stop("missing", "done", true));
        Assert.StartsWith("<bg=black>", helper.Start("missing", "start")); Assert.Equal("debug_formatter", ConsoleDebugFormatter.Name);
    }
}
