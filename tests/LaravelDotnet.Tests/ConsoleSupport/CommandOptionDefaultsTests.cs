using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandOptionDefaultsTests
{
    [Fact]
    public void DidReceiveOptionsReturnsFalseWhenAllOptionsMatchTheirDefaults()
    {
        var command = new Probe(); command.SetInput(CommandInputBinder.BindValues(command.Definition, new Dictionary<string, object?>()));
        Assert.False(command.Changed());
    }
    [Fact]
    public void DidReceiveOptionsReturnsTrueWhenAnOptionDiffersFromItsDefault()
    {
        var command = new Probe(); command.SetInput(CommandInputBinder.BindValues(command.Definition, new Dictionary<string, object?> { ["--force"] = true }));
        Assert.True(command.Changed());
    }
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-option-defaults.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void StrictOptionValuesMatchNativeTrait(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var command = new Probe(row.TryGetProperty("array", out _));
        var parameters = row.GetProperty("parameters");
        var values = parameters.ValueKind == JsonValueKind.Array ? new Dictionary<string, object?>() : parameters.EnumerateObject().ToDictionary(pair => pair.Name, pair => Decode(pair.Value));
        command.SetInput(CommandInputBinder.BindValues(command.Definition, values));
        Assert.Equal(row.GetProperty("changed").GetBoolean(), command.Changed());
    }
    [Fact]
    public void AlternateInputDoesNotAddOptionsToTheCommandDefinition()
    {
        var command = new Probe();
        var other = new CommandSignatureDefinition("other", [], command.Definition.Options.Append(new CommandOptionDefinition("extra")));
        var values = CommandInputBinder.BindValues(other, new Dictionary<string, object?> { ["--extra"] = true });
        Assert.False(command.Changed(values));
    }
    [Fact]
    public async Task RunningCommandsIncludeGlobalDefaultsAndKeepSingleArgumentWriterDelegates()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); await using var app = new ConsoleApplication(services) { ShellVerbosity = 0 };
        app.Add(new Probe());
        Assert.Equal(0, await app.CallAsync("defaults")); Assert.Equal("defaults" + Environment.NewLine, app.Output());
        Assert.Equal(1, await app.CallAsync("defaults --env=production")); Assert.Equal("changed" + Environment.NewLine, app.Output());
        Assert.Equal(0, await app.CallValuesAsync("defaults", new Dictionary<string, object?> { ["--name"] = "default-name", ["--force"] = false }));
        Assert.Equal("defaults" + Environment.NewLine, app.Output());
    }
    private static object? Decode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false,
        JsonValueKind.Number => value.GetInt32(), JsonValueKind.String => value.GetString(),
        JsonValueKind.Array => value.EnumerateArray().Select(Decode).ToArray(),
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Decode(pair.Value)), _ => throw new InvalidOperationException(),
    };
    private sealed class Probe(bool array = false) : Command
    {
        protected override string CommandName => "defaults";
        protected override IEnumerable<CommandOptionDefinition> GetOptions() => array ? [new("tags", acceptsValue: true, array: true, value: new[] { "a", "b" })] : [new("force"), new("name", acceptsValue: true, value: "default-name")];
        public bool Changed(CommandInput? values = null) => DidReceiveOptions(values);
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            var changed = Changed(); Action<string> write = Line; Action<string> info = Info;
            if (changed) info("changed"); else write("defaults");
            return ValueTask.FromResult(changed ? 1 : 0);
        }
    }
}
