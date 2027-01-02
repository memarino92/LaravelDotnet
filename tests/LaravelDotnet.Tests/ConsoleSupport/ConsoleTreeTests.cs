using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleTreeTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-trees.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task RuntimePathsAncestorOptionsAndCommandChainsMatchNative(string reference)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-trees.json")));
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider(); await using var application = new ConsoleApplication(services, version: "testing") { Invocation = "php tree-app", Shell = "" };
        var trace = new List<object>();
        foreach (var definition in fixture.RootElement.GetProperty("registries").GetProperty(row.GetProperty("registry").GetString()!).EnumerateArray()) application.Add(new ProbeCommand(application, trace, definition));
        int? status = null;
        var failure = await Record.ExceptionAsync(async () =>
        {
            if (row.GetProperty("kind").GetString() == "line") status = await application.CallAsync(row.GetProperty("input").GetString()!);
            else
            {
                var source = row.GetProperty("input");
                var values = source.ValueKind == JsonValueKind.Object ? source.EnumerateObject().ToDictionary(value => value.Name, value => Value(value.Value)) : source.EnumerateArray().Select((value, index) => new KeyValuePair<string, object?>(index.ToString(System.Globalization.CultureInfo.InvariantCulture), Value(value))).ToDictionary();
                status = await application.CallValuesAsync("tree", values);
            }
        });
        var error = row.GetProperty("error");
        if (error.ValueKind == JsonValueKind.Null) { Assert.Null(failure); Assert.Equal(row.GetProperty("status").GetInt32(), status); }
        else
        {
            if (error.GetProperty("type").GetString() == "CommandNotFoundException")
            {
                var missing = Assert.IsType<CommandNotFoundException>(failure);
                Assert.Equal(error.GetProperty("alternatives").EnumerateArray().Select(value => value.GetString()), missing.Alternatives);
            }
            else Assert.IsAssignableFrom<ArgumentException>(failure);
            Assert.Equal(error.GetProperty("message").GetString(), failure!.Message);
        }
        var actual = application.Output().Replace("\r\n", "\n", StringComparison.Ordinal); var expected = row.GetProperty("output").GetString();
        Assert.True(actual == expected, "Input: " + row.GetProperty("input").GetRawText() + "\nExpected: " + JsonSerializer.Serialize(expected) + "\nActual: " + JsonSerializer.Serialize(actual));
        Assert.True(JsonNode.DeepEquals(Normalize(JsonNode.Parse(row.GetProperty("calls").GetRawText())), Normalize(JsonSerializer.SerializeToNode(trace))), row.GetProperty("input").GetRawText() + "\n" + JsonSerializer.Serialize(trace));
        Assert.Equal(row.GetProperty("chainCleared").GetBoolean(), application.CommandChain is null);
    }
    private static object? Value(JsonElement value) => value.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.Null => null, JsonValueKind.Number => value.GetInt64(), JsonValueKind.Array => value.EnumerateArray().Select(Value).ToArray(), _ => value.GetString() };
    private static JsonNode? Normalize(JsonNode? node)
    {
        if (node is JsonObject map) return map.Count == 0 ? new JsonArray() : new JsonObject(map.Select(pair => new KeyValuePair<string, JsonNode?>(pair.Key, Normalize(pair.Value))));
        if (node is JsonArray array) return new JsonArray(array.Select(Normalize).ToArray());
        return node?.DeepClone();
    }
    private sealed class ProbeCommand : IConsoleCommand
    {
        private readonly ConsoleApplication application;
        private readonly List<object> trace;
        private readonly int status;
        public ProbeCommand(ConsoleApplication application, List<object> trace, JsonElement spec)
        {
            this.application = application; this.trace = trace; status = spec.GetProperty("status").GetInt32();
            Definition = new(spec.GetProperty("name").GetString()!, spec.GetProperty("arguments").EnumerateArray().Select(argument => new CommandArgumentDefinition(argument.GetString()!)),
                spec.GetProperty("options").EnumerateArray().Select(option => { var mode = option.GetProperty("mode").GetInt32(); return new CommandOptionDefinition(option.GetProperty("name").GetString()!, option.GetProperty("shortcut").GetString(), acceptsValue: (mode & 4) != 0, valueRequired: (mode & 2) != 0, array: (mode & 8) != 0, value: Value(option.GetProperty("default"))); }));
            Aliases = spec.GetProperty("aliases").EnumerateArray().Select(value => value.GetString()!).ToArray(); IsHidden = spec.GetProperty("hidden").GetBoolean();
        }
        public CommandSignatureDefinition Definition { get; }
        public IReadOnlyList<string> Aliases { get; }
        public bool IsHidden { get; }
        public string Description => "Command " + Definition.Name;
        public ValueTask<int> ExecuteAsync(CommandInput input, CommandRunner runner, TextWriter output, TextReader reader, CancellationToken cancellationToken)
        {
            var chain = application.CommandChain;
            var queries = new[] { "tree", "t", "tree:branch", "tree:leaf", "tree:implicit", "outside", "tree:alias", "missing" }.ToDictionary(query => query, query => chain?.GetCommand(query)?.Definition.Name);
            trace.Add(new { command = Definition.Name, arguments = input.Arguments(), options = input.Options(), chain = chain is null ? null : new {
                commands = chain.Commands.Select(command => command.Definition.Name).ToArray(), inputs = chain.Inputs.Select(value => new { arguments = value.Arguments(), options = value.Options() }).ToArray(),
                queries, classCommand = chain.GetCommand<ProbeCommand>()?.Definition.Name, classInputSame = ReferenceEquals(chain.GetInput<ProbeCommand>(), input) } });
            output.WriteLine("ran:" + Definition.Name); return ValueTask.FromResult(status);
        }
    }
}
