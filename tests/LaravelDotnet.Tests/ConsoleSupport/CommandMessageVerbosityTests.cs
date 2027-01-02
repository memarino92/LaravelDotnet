using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandMessageVerbosityTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-message-verbosity.json")));
        var index = 0; foreach(var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void DefaultsAndAliasesMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var buffer = new StringWriter { NewLine = row.GetProperty("newline").GetString()! };
        using var output = new OutputStyle(buffer) { Verbosity = (ConsoleVerbosity)row.GetProperty("writerLevel").GetInt32() };
        var command = new Probe(); command.SetOutput(output); command.Configure(row.GetProperty("initial"));
        Assert.Equal(row.GetProperty("before").GetInt32(), (int)command.Read());
        var level = row.GetProperty("level"); Assert.Equal(row.GetProperty("parsed").GetInt32(), (int)command.Read(level));
        command.Messages(level); command.Configure(level);
        Assert.Equal(row.GetProperty("after").GetInt32(), (int)command.Read());
        command.Line("default"); command.Line("styled", "info");
        Assert.Equal(row.GetProperty("output").GetString(), buffer.ToString());
        Assert.Equal(row.GetProperty("writerAfter").GetInt32(), (int)output.Verbosity);
    }
    private sealed class Probe : Command
    {
        public void Configure(JsonElement level) { if(level.ValueKind == JsonValueKind.Number) SetVerbosity((ConsoleVerbosity)level.GetInt32()); else SetVerbosity(level.GetString()); }
        public ConsoleVerbosity Read() => ParseVerbosity();
        public ConsoleVerbosity Read(JsonElement level) => level.ValueKind == JsonValueKind.Number ? (ConsoleVerbosity)level.GetInt32() : ParseVerbosity(level.GetString());
        public void Messages(JsonElement level)
        {
            if(level.ValueKind == JsonValueKind.Number)
            {
                var minimum=(ConsoleVerbosity)level.GetInt32(); Info("info",minimum); Comment("comment",minimum); Question("question",minimum); Error("error",minimum); Warn("warn",minimum); Alert("alert",minimum);
            }
            else
            {
                var verbosity=level.GetString(); Info("info",verbosity); Comment("comment",verbosity); Question("question",verbosity); Error("error",verbosity); Warn("warn",verbosity); Alert("alert",verbosity);
            }
        }
    }
}
