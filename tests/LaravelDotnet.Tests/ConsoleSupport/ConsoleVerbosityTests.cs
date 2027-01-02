using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleVerbosityTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-verbosity.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    public static IEnumerable<object[]> NestedCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-verbosity.json")));
        foreach (var row in fixture.RootElement.GetProperty("nested").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(NestedCases))]
    public async Task NestedCallsShareOutputAndSilentCallsUseImmutableNullOutput(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var trace = new Trace(); using var services = new ServiceCollection().AddSingleton(trace).BuildServiceProvider();
        await using var app = new ConsoleApplication(services); app.Add(new Parent(trace));
        Assert.Equal(row.GetProperty("status").GetInt32(), await app.CallAsync(row.GetProperty("input").GetString()!));
        Assert.Equal(row.GetProperty("levels").EnumerateArray().Select(level => level.GetInt32()), trace.Levels);
        Assert.Equal(row.GetProperty("output").GetString()!.Replace("\r\n", "\n", StringComparison.Ordinal), app.Output().Replace("\r\n", "\n", StringComparison.Ordinal));
    }
    private sealed class Trace { public List<int> Levels { get; } = []; }
    private sealed class Parent(Trace trace) : Command
    {
        protected override string Signature => "parent {--child-quiet} {--child-silent} {--mutate}";
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            trace.Levels.Add((int)GetOutput().Verbosity); var values = new Dictionary<string, object?>();
            if (Option("child-quiet") is true) values["--quiet"] = true;
            if (Option("mutate") is true) values["--mutate"] = true;
            var status = await CallValuesAsync<Child>(values, silent: Option("child-silent") is true, cancellationToken);
            trace.Levels.Add((int)GetOutput().Verbosity); Line("parent", ConsoleVerbosity.Quiet); return status;
        }
    }
    private sealed class Child(Trace trace) : Command
    {
        protected override string Signature => "child {--mutate}";
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            trace.Levels.Add((int)GetOutput().Verbosity);
            if (Option("mutate") is true) GetOutput().Verbosity = ConsoleVerbosity.Debug;
            trace.Levels.Add((int)GetOutput().Verbosity);
            foreach (var minimum in new[] { 16, 32, 64, 128, 256 }) Line("child:" + minimum, (ConsoleVerbosity)minimum);
            return ValueTask.FromResult(9);
        }
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task ApplicationThresholdsMatchNativeCalls(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider();
        await using var app = new ConsoleApplication(services, version: "testing") { ShellVerbosity = row.GetProperty("shell").GetInt32() };
        var probe = new Probe(); app.Add(probe);
        using var buffer = new StringWriter(); using var writer = new OutputStyle(buffer) { Verbosity = (ConsoleVerbosity)row.GetProperty("initial").GetInt32() };
        int? status = null;
        var error = await Record.ExceptionAsync(async () =>
        {
            if (row.GetProperty("kind").GetString() == "line") status = await app.CallAsync(row.GetProperty("input").GetString()!, output: writer);
            else
            {
                var input = row.GetProperty("input");
                var values = input.ValueKind == JsonValueKind.Array ? new Dictionary<string, object?>() : input.EnumerateObject().ToDictionary(pair => pair.Name, pair => pair.Value.ValueKind switch
                {
                    JsonValueKind.Number => (object?)pair.Value.GetInt32(), JsonValueKind.True => true, JsonValueKind.False => false,
                    JsonValueKind.String => pair.Value.GetString(), _ => null,
                });
                status = await app.CallValuesAsync("io", values, output: writer);
            }
        });
        Assert.Equal(row.GetProperty("error").GetString(), error?.Message);
        Assert.Equal(row.GetProperty("status").ValueKind == JsonValueKind.Null ? null : (int?)row.GetProperty("status").GetInt32(), status);
        Assert.Equal(row.GetProperty("level").ValueKind == JsonValueKind.Null ? null : (int?)row.GetProperty("level").GetInt32(), probe.Level);
        Assert.Equal(row.GetProperty("finalLevel").GetInt32(), (int)writer.Verbosity);
        Assert.Equal(row.GetProperty("output").GetString()!.Replace("\r\n", "\n", StringComparison.Ordinal), buffer.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }
    private sealed class Probe : Command
    {
        public int? Level;
        protected override string Signature => "io {rest?*}";
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            Level = (int)GetOutput().Verbosity;
            foreach (var minimum in new[] { 16, 32, 64, 128, 256 }) Line("level:" + minimum, (ConsoleVerbosity)minimum);
            return ValueTask.FromResult(7);
        }
    }
}
