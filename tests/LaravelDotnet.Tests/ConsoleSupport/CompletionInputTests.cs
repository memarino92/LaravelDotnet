using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CompletionInputTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        foreach (var row in fixture.RootElement.GetProperty("completionInputs").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void CursorStateAndTolerantBindingMatchNative(string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        var definition = new CommandSignatureDefinition("", [new("command", required: true), new("name", value: "default"), new("rest", array: true)],
            [new("required", "r", valueRequired: true), new("optional", "o", acceptsValue: true), new("flag", "f"), new("feature", negatable: true), new("secret", "s", valueRequired: true, hidden: true)]);
        var input = CompletionInput.FromTokens(row.GetProperty("tokens").EnumerateArray().Select(value => value.GetString()!), row.GetProperty("current").GetInt32()).Bind(definition);
        var type = input.Type switch { CompletionType.ArgumentValue => "argument_value", CompletionType.OptionValue => "option_value", CompletionType.OptionName => "option_name", _ => "none" };
        Assert.Equal(row.GetProperty("type").GetString(), type);
        Assert.Equal(row.GetProperty("name").GetString(), input.Name);
        Assert.Equal(row.GetProperty("value").GetString(), input.Value);
        Assert.Equal(row.GetProperty("first").GetString(), input.FirstArgument);
        Assert.Equal(row.GetProperty("display").GetString(), input.ToString());
        Equal(row.GetProperty("arguments"), input.Input.Arguments()); Equal(row.GetProperty("options"), input.Input.Options());
        Assert.Equal(input.Type == CompletionType.ArgumentValue && input.Name == "name", input.MustSuggestArgumentValuesFor("name"));
        Assert.Equal(input.Type == CompletionType.OptionValue && input.Name == "required", input.MustSuggestOptionValuesFor("required"));
    }
    private static void Equal(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), expected.GetRawText() + " != " + JsonSerializer.Serialize(actual));
}
