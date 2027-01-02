using System.Collections;
using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

[Collection("Console tables")]
public sealed class ConsoleStyleTableTests
{
    [Fact]
    public void EachFactoryCallClonesTheGuideAndLeavesTheWriterOpen()
    {
        using var buffer = new StringWriter();
        using (var output = new OutputStyle(buffer))
        {
            var original = ConsoleTable.GetStyleDefinition("symfony-style-guide"); var first = output.CreateTable(); var second = output.CreateTable();
            Assert.NotSame(original, first.Style); Assert.NotSame(first.Style, second.Style);
            first.Style.CellHeaderFormat = "changed:%s";
            Assert.Equal("<info>%s</info>", second.Style.CellHeaderFormat); Assert.NotEqual("changed:%s", original.CellHeaderFormat);
        }
        buffer.Write("open"); Assert.Equal("open", buffer.ToString());
    }

    [Fact]
    public void InvalidDefinitionEntriesAndNullTablesFailBeforeOutput()
    {
        using var buffer = new StringWriter(); using var output = new OutputStyle(buffer);
        Assert.Throws<ArgumentException>(() => output.DefinitionList("title", 42));
        Assert.Throws<ArgumentNullException>(() => output.DefinitionList(null!));
        Assert.Throws<ArgumentNullException>(() => output.Table(null!, Array.Empty<object>()));
        Assert.Throws<ArgumentNullException>(() => output.HorizontalTable(Array.Empty<object>(), null!));
        Assert.Throws<ArgumentException>(() => output.Table("headers", Array.Empty<object>()));
        Assert.Equal("", buffer.ToString());
    }

    [Fact]
    public void DefinitionEntriesKeepTheirOrderAndAreNotMutated()
    {
        using var buffer = new StringWriter(); using var output = new OutputStyle(buffer);
        var entry = new Dictionary<string, object?> { ["first"] = "one", ["second"] = "two" };
        output.DefinitionList(entry);
        Assert.Contains("first", buffer.ToString()); Assert.DoesNotContain("second", buffer.ToString());
        Assert.Equal(new[] { "first", "second" }, entry.Keys); Assert.Equal(new object?[] { "one", "two" }, entry.Values);
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-style-tables.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static object? Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.String => value.GetString(), JsonValueKind.True => true, JsonValueKind.False => false,
        JsonValueKind.Number => value.GetInt64(), JsonValueKind.Array => value.EnumerateArray().Select(Value).ToArray(),
        JsonValueKind.Object when value.GetProperty("kind").GetString() == "separator" => new ConsoleTableSeparator(),
        JsonValueKind.Object when value.GetProperty("kind").GetString() == "cell" => new ConsoleTableCell(value.GetProperty("value").GetString()!, value.GetProperty("rowSpan").GetInt32(), value.GetProperty("columnSpan").GetInt32()),
        JsonValueKind.Object => value.GetProperty("entries").EnumerateArray().ToDictionary(entry => Convert.ToString(Value(entry[0]), System.Globalization.CultureInfo.InvariantCulture)!, entry => Value(entry[1])),
        _ => throw new InvalidOperationException()
    };

    [Theory, MemberData(nameof(Cases))]
    public void HelpersMatchThePinnedStyleGuide(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var buffer = new StringWriter { NewLine = row.GetProperty("newline").GetString()! }; using var error = new StringWriter();
        using var channel = new ConsoleOutput(buffer, error, (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(), row.GetProperty("decorated").GetBoolean(), new ConsoleFormatter(colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false), () => 80);
        using var output = new OutputStyle(row.GetProperty("channel").GetBoolean() ? channel : buffer, () => 80)
        { Verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(), Formatter = new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(), colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false) };
        if (row.GetProperty("prefix").ValueKind != JsonValueKind.Null) output.Write(row.GetProperty("prefix").GetString());
        var headers = (object?[])Value(row.GetProperty("headers"))!; var rows = (object?[])Value(row.GetProperty("rows"))!; ConsoleTable? table = null;
        switch (row.GetProperty("operation").GetString())
        {
            case "definitionList": output.DefinitionList(headers); break;
            case "table": output.Table(headers, rows); break;
            case "horizontalTable": output.HorizontalTable(headers, rows); break;
            default:
                table = output.CreateTable().SetHeaders(headers).SetRows(rows);
                var extra = row.GetProperty("extra");
                if (extra.TryGetProperty("entries", out var entries)) foreach (var entry in entries.EnumerateArray())
                {
                    switch (entry[0].GetString())
                    {
                        case "verbosity": output.Verbosity = (ConsoleVerbosity)entry[1].GetInt32(); break;
                        case "infoColor": output.Formatter.SetStyle("info", new ConsoleFormatStyle(entry[1].GetString(), colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false)); break;
                        case "replaceFormatter": output.Formatter = new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(), new Dictionary<string, IConsoleFormatStyle> { ["info"] = new ConsoleFormatStyle("red", colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false) }, ConsoleColorMode.Ansi4, supportsHyperlinks: false); break;
                        case "horizontal": table.SetHorizontal(entry[1].GetBoolean()); break;
                        case "maxWidth": table.SetColumnMaxWidth(0, entry[1].GetInt32()); break;
                    }
                }
                table.Render();
                if (extra.TryGetProperty("entries", out entries)) foreach (var entry in entries.EnumerateArray()) if (entry[0].GetString() == "append") table.AppendRow((IEnumerable)Value(entry[1])!);
                break;
        }
        if (row.GetProperty("after").GetBoolean()) output.Text("after");
        Assert.Equal(row.GetProperty("output").GetString(), buffer.ToString()); Assert.Equal("", error.ToString());
        Assert.Equal(row.GetProperty("count").GetInt32(), output.NewLinesWritten); Assert.Equal(row.GetProperty("written").GetBoolean(), output.NewLineWritten);
        Assert.Equal(row.GetProperty("registryHeader").GetString(), ConsoleTable.GetStyleDefinition("symfony-style-guide").CellHeaderFormat);
        if (table is not null) Assert.Equal(row.GetProperty("tableHeader").GetString(), table.Style.CellHeaderFormat);
    }
}
