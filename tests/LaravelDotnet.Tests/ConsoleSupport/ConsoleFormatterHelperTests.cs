using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleFormatterHelperTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-formatter-helper.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void HelperMarkupAndRenderingMatchPinnedFormatter(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; var arguments = row.GetProperty("arguments");
        var markup = row.GetProperty("operation").GetString() switch
        {
            "formatSection" => ConsoleFormatterHelper.FormatSection(arguments[0].GetString()!, arguments[1].GetString()!, arguments[2].GetString()!),
            "formatBlock" when arguments[0].ValueKind == JsonValueKind.Array => ConsoleFormatterHelper.FormatBlock(arguments[0].EnumerateArray().Select(value => value.GetString()!), arguments[1].GetString()!, arguments[2].GetBoolean()),
            "formatBlock" => ConsoleFormatterHelper.FormatBlock(arguments[0].GetString()!, arguments[1].GetString()!, arguments[2].GetBoolean()),
            "truncate" => ConsoleFormatterHelper.Truncate(arguments[0].GetString()!, arguments[1].GetInt32(), arguments[2].GetString()!),
            _ => throw new InvalidOperationException("Unexpected native formatter-helper operation."),
        };
        Assert.Equal(row.GetProperty("markup").GetString(), markup);
        Assert.Equal(row.GetProperty("plain").GetString(), new ConsoleFormatter(false, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false).Format(markup));
        Assert.Equal(row.GetProperty("decorated").GetString(), new ConsoleFormatter(true, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false).Format(markup));
    }
    [Fact]
    public void EnumerableMessagesAreConsumedOnceBeforeAlignment()
    {
        var enumerations = 0;
        IEnumerable<string> Messages()
        {
            Assert.Equal(1, ++enumerations); yield return "long"; yield return "x";
        }
        Assert.Equal("<info> long </info>\n<info> x    </info>", ConsoleFormatterHelper.FormatBlock(Messages(), "info"));
        Assert.Equal("formatter", ConsoleFormatterHelper.Name);
    }
}
