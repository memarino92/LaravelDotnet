using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class StructuredCommandInputTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-command.json")));
        foreach (var row in fixture.RootElement.GetProperty("structuredInputs").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, fixture.RootElement.GetProperty("structuredSignature").GetString()!, row.GetRawText()];
    }

    [Theory, MemberData(nameof(Cases))]
    public void NamedAndPositionalValuesMatchProductionArrayInput(string source, string signature, string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        var definition = row.GetProperty("definition").GetString() switch
        {
            "manual" => new CommandTests.ManualCommand().Definition,
            "numeric" => CommandSignatureParser.Parse("sample {2} {--2=default}"),
            _ => CommandSignatureParser.Parse(signature)
        };
        var parameters = Map(row.GetProperty("input"));
        if (row.GetProperty("error").ValueKind != JsonValueKind.Null)
        {
            var error = row.GetProperty("error");
            Assert.Contains(error.GetProperty("type").GetString(), new[] { "InvalidArgumentException", "InvalidOptionException", "RuntimeException" });
            var failure = Assert.Throws<CommandInputException>(() => CommandInputBinder.BindValues(definition, parameters));
            Assert.Equal(error.GetProperty("message").GetString(), failure.Message);
            Assert.Equal(error.GetProperty("type").GetString() == "InvalidArgumentException" ? CommandInputError.UnexpectedArgument : CommandInputError.InvalidOption, failure.Error);
            return;
        }
        var input = CommandInputBinder.BindValues(definition, parameters);
        Equal(row.GetProperty("arguments"), input.Arguments(), source);
        Equal(row.GetProperty("options"), input.Options(), source);
        var command = new Command(); command.SetInput(input);
        foreach (var read in row.GetProperty("reads").EnumerateArray())
        {
            var key = read.GetProperty("key").GetString()!; var argument = read.GetProperty("kind").GetString() == "argument";
            Assert.Equal(read.GetProperty("exists").GetBoolean(), argument ? command.HasArgument(key) : command.HasOption(key));
            Equal(read.GetProperty("value"), argument ? command.Argument(key) : command.Option(key), source + ": " + key);
        }
    }

    [Fact]
    public void BindingDetachesCallerArraysAndRetainsTypedOptionValues()
    {
        var values = new object?[] { 2, false };
        var input = CommandInputBinder.BindValues("sample {argument?} {--items=*} {--flag}", new Dictionary<string, object?> { ["argument"] = 3L, ["--items"] = values, ["--flag"] = false });
        values[0] = "changed";
        Assert.Equal(3L, input.Input("argument")); Assert.False(input.Boolean("flag"));
        Assert.Equal(new object?[] { 2, false }, input.Array("items").Values);
    }

    private static Dictionary<string, object?> Map(JsonElement value) => value.ValueKind == JsonValueKind.Array
        ? value.EnumerateArray().Select((item, index) => KeyValuePair.Create(index.ToString(CultureInfo.InvariantCulture), Decode(item))).ToDictionary()
        : value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Decode(pair.Value));
    private static object? Decode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetInt64(), JsonValueKind.Array => value.EnumerateArray().Select(Decode).ToArray(), _ => Map(value)
    };
    private static void Equal(JsonElement expected, object? actual, string source) =>
        Assert.True(JsonNode.DeepEquals(Normalize(JsonNode.Parse(expected.GetRawText())), Normalize(JsonSerializer.SerializeToNode(actual))), source + ": " + expected.GetRawText() + " != " + JsonSerializer.Serialize(actual));
    private static JsonNode? Normalize(JsonNode? value) => value switch
    {
        JsonArray array => new JsonObject(array.Select((item, index) => KeyValuePair.Create(index.ToString(CultureInfo.InvariantCulture), Normalize(item)))),
        JsonObject map => new JsonObject(map.Select(pair => KeyValuePair.Create(pair.Key, Normalize(pair.Value)))), _ => value?.DeepClone()
    };
}
