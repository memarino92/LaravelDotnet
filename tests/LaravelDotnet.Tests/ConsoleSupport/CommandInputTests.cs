using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandInputTests
{
    [Fact]
    public void ContainerSnapshotsSelectionsAndCallbacksPreserveOwner()
    {
        var nested = new Dictionary<string, object?> { ["owner"] = "argument" };
        var input = new CommandInput(new Dictionary<string, object?> { ["nested"] = nested, ["nil"] = null },
            new Dictionary<string, object?> { ["nested"] = new Dictionary<string, object?> { ["owner"] = "option", ["extra"] = true }, ["force"] = false });
        nested["owner"] = "changed";
        Assert.Equal("argument", input.Input("nested.owner"));
        Assert.False(input.Has("nested.extra"));
        Assert.True(input.Exists("nil"));
        Assert.False(input.Filled("nil"));
        Assert.True(input.Filled("force"));
        Assert.Same(input, input.WhenHas("nil", _ => null));
        Assert.Same(input, input.WhenFilled("force", _ => false));
        Assert.Same(input, input.WhenMissing("absent", _ => 0));
        Assert.Equal("fallback", input.WhenHas("absent", _ => throw new InvalidOperationException(), () => "fallback"));
        var snapshot = Assert.IsType<Dictionary<string, object?>>(input.Arguments()["nested"]);
        snapshot["owner"] = "changed";
        Assert.Equal("argument", input.Input("nested.owner"));
        Assert.IsType<LaravelDotnet.Support.Stringable>(input.String("nested.owner"));
        Assert.Equal("argument", input.Str("nested.owner").ToString());
        Assert.Single(input.Only("missing", "force"));
        Assert.Null(input.All("missing")["missing"]);
        Assert.Equal(3, input.Count);
    }

    public static IEnumerable<object[]> Bindings()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-input.json")));
        foreach (var row in fixture.RootElement.GetProperty("bindings").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }

    [Theory, MemberData(nameof(Bindings))]
    public void NativeBindingObservations(string source, string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        var signature = row.GetProperty("signature").GetString()!;
        var tokens = row.GetProperty("tokens").EnumerateArray().Select(value => value.GetString()!).ToArray();
        if (row.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
        {
            var exception = Assert.Throws<CommandInputException>(() => CommandInputBinder.Bind(signature, tokens));
            Assert.Equal(error.GetProperty("message").GetString(), exception.Message);
            Assert.Equal(error.GetProperty("type").GetString() switch { "LogicException" => CommandInputError.InvalidDefinition, "UnexpectedArgumentException" => CommandInputError.UnexpectedArgument, _ => CommandInputError.InvalidOption }, exception.Error);
            return;
        }
        var actual = CommandInputBinder.Bind(signature, tokens); var expected = row.GetProperty("result");
        Equal(expected.GetProperty("arguments"), actual.Arguments(), source);
        Equal(expected.GetProperty("options"), actual.Options(), source);
        Equal(expected.GetProperty("all"), actual.All(), source);
        Equal(expected.GetProperty("selection"), actual.All("user", "queue", "nested.owner", "missing"), source);
        Equal(expected.GetProperty("only"), actual.Only("user", "queue", "missing"), source);
    }

    private static void Equal(JsonElement expected, object actual, string source)
    {
        var native = Normalize(JsonNode.Parse(expected.GetRawText()));
        Assert.True(JsonNode.DeepEquals(native, Normalize(JsonSerializer.SerializeToNode(actual))), source + ": " + expected.GetRawText() + " != " + JsonSerializer.Serialize(actual));
    }

    // PHP sequential arrays and CLR numeric-key dictionaries share the same key/value graph.
    private static JsonNode? Normalize(JsonNode? node) => node switch
    {
        JsonArray array => new JsonObject(array.Select((value, index) => KeyValuePair.Create(index.ToString(System.Globalization.CultureInfo.InvariantCulture), Normalize(value)))),
        JsonObject map => new JsonObject(map.Select(pair => KeyValuePair.Create(pair.Key, Normalize(pair.Value)))),
        _ => node?.DeepClone()
    };
}
