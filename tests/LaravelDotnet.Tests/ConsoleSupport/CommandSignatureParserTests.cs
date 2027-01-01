using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandSignatureParserTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-parser.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetProperty("expression").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalInputsAndNativeModelObservationsReplay(string source, string expression, string reference)
    {
        using var document = JsonDocument.Parse(reference); var expected = document.RootElement;
        if (expected.GetProperty("error").ValueKind != JsonValueKind.Null)
        {
            Assert.Equal("InvalidArgumentException", expected.GetProperty("error").GetProperty("type").GetString());
            var error = Assert.Throws<ArgumentException>(() => CommandSignatureParser.Parse(expression));
            Assert.Equal(expected.GetProperty("error").GetProperty("message").GetString(), error.Message); return;
        }
        var result = CommandSignatureParser.Parse(expression);
        var observed = new { name = result.Name,
            arguments = result.Arguments.Select(value => new { name = value.Name, required = value.IsRequired, array = value.IsArray, description = value.Description, @default = value.DefaultValue }),
            options = result.Options.Select(value => new { name = value.Name, shortcut = value.Shortcut, acceptValue = value.AcceptsValue, valueRequired = value.IsValueRequired, valueOptional = value.IsValueOptional, array = value.IsArray, negatable = value.IsNegatable, description = value.Description, @default = value.DefaultValue }) };
        var native = new JsonObject { ["name"] = expected.GetProperty("name").GetString(), ["arguments"] = JsonNode.Parse(expected.GetProperty("arguments").GetRawText()), ["options"] = JsonNode.Parse(expected.GetProperty("options").GetRawText()) };
        Assert.True(JsonNode.DeepEquals(native, JsonSerializer.SerializeToNode(observed)), source);
    }
    [Fact]
    public void EveryOriginalTestContributesCapturedInputs()
    {
        string[] expected = ["testBasicParameterParsing", "testShortcutNameParsing", "testDefaultValueParsing", "testArgumentDefaultValue", "testOptionDefaultValue", "testNameIsSpacesException", "testNameInEmptyException"];
        Assert.Equal(expected.Order(), Cases().Select(row => (string)row[0]).Where(source => !source.StartsWith("policy:", StringComparison.Ordinal)).Distinct().Order());
    }
    [Fact]
    public void LongDefaultsAndUnclosedTokensKeepTheirLiteralMeaning()
    {
        var value = new string('x', 32_000); var parsed = CommandSignatureParser.Parse("sample {value=" + value + "}");
        Assert.Equal(value, parsed.Arguments[0].DefaultValue);
        var unclosed = CommandSignatureParser.Parse("sample " + new string('{', 32_000)); Assert.Empty(unclosed.Arguments); Assert.Empty(unclosed.Options);
    }
    [Fact]
    public void DefinitionsAndArrayDefaultsAreImmutableIndependentSnapshots()
    {
        var first = CommandSignatureParser.Parse("sample {values=*one,two} {--tags=*a,b}"); var second = CommandSignatureParser.Parse("sample {values=*one,two} {--tags=*a,b}");
        Assert.Throws<NotSupportedException>(() => ((IList)first.Arguments).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList)first.Options).Clear());
        var argument = Assert.IsAssignableFrom<IList>(first.Arguments[0].DefaultValue); var option = Assert.IsAssignableFrom<IList>(first.Options[0].DefaultValue);
        Assert.Throws<NotSupportedException>(() => argument[0] = "changed"); Assert.Throws<NotSupportedException>(() => option.Clear());
        Assert.NotSame(first.Arguments[0].DefaultValue, second.Arguments[0].DefaultValue); Assert.Equal(new[] { "one", "two" }, Assert.IsAssignableFrom<IEnumerable<string>>(second.Arguments[0].DefaultValue));
        Assert.Throws<ArgumentNullException>(() => CommandSignatureParser.Parse(null!));
    }
}
