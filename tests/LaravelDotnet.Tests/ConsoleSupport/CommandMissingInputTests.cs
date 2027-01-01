using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandMissingInputTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        var index = 0; foreach (var row in fixture.RootElement.GetProperty("promptExecutions").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task MissingScalarAndArrayInputsMatchOriginalNativeFixtures(int index, string reference)
    {
        Assert.True(index >= 0); using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider(); using var application = new ConsoleApplication(services);
        var runner = new CommandRunner(services); var array = row.GetProperty("kind").GetString() == "array";
        var command = new PromptFixture(array);
        var definition = new CommandSignatureDefinition(command.Name!, application.Definition.Arguments.Concat(command.Definition.Arguments), command.Definition.Options.Concat(application.Definition.Options));
        var values = new Dictionary<string, object?> { ["command"] = command.Name };
        if (row.GetProperty("input").ValueKind == JsonValueKind.Object)
            foreach (var property in row.GetProperty("input").EnumerateObject()) values[property.Name] = Decode(property.Value);
        var input = CommandInputBinder.BindValues(definition, values, false);
        async Task<int> Execute() => await ((IConsoleCommand)command).ExecuteAsync(input, runner, TextWriter.Null, TextReader.Null, CancellationToken.None);
        if (row.GetProperty("error").ValueKind != JsonValueKind.Null)
        {
            var failure = await Assert.ThrowsAsync<CommandInputException>(Execute);
            Assert.Equal(row.GetProperty("error").GetProperty("message").GetString(), failure.Message);
        }
        else Assert.Equal(row.GetProperty("status").GetInt32(), await Execute());
        Assert.Equal(row.GetProperty("prompted").GetBoolean(), command.Prompted);
        Equal(row.GetProperty("value"), command.Argument(array ? "names" : "name")); Equal(row.GetProperty("options"), command.Options());
    }
    private static object? Decode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(),
        JsonValueKind.Array => value.EnumerateArray().Select(Decode).ToArray(), _ => value.GetInt64()
    };
    private static void Equal(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(Normalize(JsonNode.Parse(expected.GetRawText())), Normalize(JsonSerializer.SerializeToNode(actual))), expected.GetRawText() + " != " + JsonSerializer.Serialize(actual));
    private static JsonNode? Normalize(JsonNode? value) => value switch
    {
        JsonArray array => new JsonObject(array.Select((item, index) => KeyValuePair.Create(index.ToString(CultureInfo.InvariantCulture), Normalize(item)))),
        JsonObject map => new JsonObject(map.Select(pair => KeyValuePair.Create(pair.Key, Normalize(pair.Value)))), _ => value?.DeepClone()
    };
    private sealed class PromptFixture(bool array) : Command, IPromptsForMissingInput
    {
        public bool Prompted { get; private set; }
        protected override string Signature => array ? "fake-command-for-testing-array {names* : An array argument}" : "fake-command-for-testing {name : An argument}";
        protected override ValueTask<object?> PromptForMissingArgumentAsync(CommandArgumentDefinition argument, CancellationToken cancellationToken) { Prompted = true; return ValueTask.FromResult<object?>("foo"); }
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }
}
