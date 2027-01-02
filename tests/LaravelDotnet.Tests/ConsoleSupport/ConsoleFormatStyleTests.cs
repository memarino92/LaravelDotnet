using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleFormatStyleTests
{
    public static IEnumerable<object[]> Cases() => Rows("cases");
    public static IEnumerable<object[]> Conversions() => Rows("conversions");
    public static IEnumerable<object[]> Mutations() => Rows("mutations");
    private static IEnumerable<object[]> Rows(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-format-styles.json")));
        foreach (var row in fixture.RootElement.GetProperty(name).EnumerateArray()) yield return [row.GetRawText()];
    }
    private static ConsoleColorMode Mode(JsonElement row) => Enum.Parse<ConsoleColorMode>(row.GetProperty("mode").GetString()!);
    private static string[] Options(JsonElement value) => value.EnumerateArray().Select(option => option.GetString()!).ToArray();
    [Theory, MemberData(nameof(Cases))]
    public void NamedAndRgbStylesMatchNative(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement; string? result = null;
        var error = Record.Exception(() => result = new ConsoleFormatStyle(row.GetProperty("foreground").GetString(), row.GetProperty("background").GetString(), Options(row.GetProperty("options")), Mode(row), false).Apply("A\nβ\\\0"));
        Assert.Equal(row.GetProperty("error").GetString(), error?.Message); Assert.Equal(row.GetProperty("result").GetString(), result);
    }
    [Theory, MemberData(nameof(Conversions))]
    public void ColorQuantizationMatchesAllNativeGraysAndThresholds(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement; string? result = null;
        var error = Record.Exception(() => result = ConsoleFormatStyle.ConvertHex(row.GetProperty("hex").GetString()!, Mode(row)));
        Assert.Equal(row.GetProperty("error").GetString(), error?.Message); Assert.Equal(row.GetProperty("result").GetString(), result);
    }
    [Theory, MemberData(nameof(Mutations))]
    public void OrderedMutationsInvalidSettersAndHyperlinksMatchNative(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var style = new ConsoleFormatStyle("red", options: ["bold"], colorMode: Mode(row), supportsHyperlinks: row.GetProperty("links").GetBoolean());
        foreach (var step in row.GetProperty("steps").EnumerateArray())
        {
            var value = step.GetProperty("value");
            var error = Record.Exception(() =>
            {
                switch (step.GetProperty("operation").GetString())
                {
                    case "foreground": style.SetForeground(value.GetString()); break;
                    case "background": style.SetBackground(value.GetString()); break;
                    case "option": style.SetOption(value.GetString()!); break;
                    case "unset": style.UnsetOption(value.GetString()!); break;
                    case "options": style.SetOptions(Options(value)); break;
                    case "href": style.SetHref(value.GetString()!); break;
                }
            });
            Assert.Equal(step.GetProperty("error").GetString(), error?.Message); Assert.Equal(step.GetProperty("result").GetString(), style.Apply("text"));
        }
    }
    // Direct ports of all four original ColorTest and six OutputFormatterStyleTest methods.
    [Fact] public void Ansi4Colors()
    {
        Assert.Equal(" ", new ConsoleFormatStyle().Apply(" "));
        Assert.Equal("\u001b[31;43m \u001b[39;49m", new ConsoleFormatStyle("red", "yellow").Apply(" "));
        Assert.Equal("\u001b[91;103m \u001b[39;49m", new ConsoleFormatStyle("bright-red", "bright-yellow").Apply(" "));
        Assert.Equal("\u001b[31;43;4m \u001b[39;49;24m", new ConsoleFormatStyle("red", "yellow", ["underscore"]).Apply(" "));
    }
    [Fact] public void TrueColors()
    {
        foreach (var pair in new[] { ("#fff", "#000"), ("#ffffff", "#000000") }) Assert.Equal("\u001b[38;2;255;255;255;48;2;0;0;0m \u001b[39;49m", new ConsoleFormatStyle(pair.Item1, pair.Item2, colorMode: ConsoleColorMode.Ansi24).Apply(" "));
    }
    [Fact] public void DegradedTrueColorsToAnsi4()
    {
        foreach (var pair in new[] { ("#f00", "#ff0"), ("#c0392b", "#f1c40f") }) Assert.Equal("\u001b[31;43m \u001b[39;49m", new ConsoleFormatStyle(pair.Item1, pair.Item2, colorMode: ConsoleColorMode.Ansi4).Apply(" "));
    }
    [Fact] public void DegradedTrueColorsToAnsi8()
    {
        Assert.Equal("\u001b[38;5;210;48;5;146m \u001b[39;49m", new ConsoleFormatStyle("#f57255", "#8993c0", colorMode: ConsoleColorMode.Ansi8).Apply(" "));
        Assert.Equal("\u001b[38;5;16;48;5;231m \u001b[39;49m", new ConsoleFormatStyle("#000000", "#ffffff", colorMode: ConsoleColorMode.Ansi8).Apply(" "));
    }
    [Fact] public void Constructor()
    {
        Assert.Equal("\u001b[32;40;1;4mfoo\u001b[39;49;22;24m", new ConsoleFormatStyle("green", "black", ["bold", "underscore"]).Apply("foo"));
        Assert.Equal("\u001b[31;5mfoo\u001b[39;25m", new ConsoleFormatStyle("red", options: ["blink"]).Apply("foo"));
        Assert.Equal("\u001b[47mfoo\u001b[49m", new ConsoleFormatStyle(background: "white").Apply("foo"));
    }
    [Fact] public void Foreground()
    {
        var style = new ConsoleFormatStyle();
        foreach (var pair in new[] { ("black", "30"), ("blue", "34"), ("default", "39") }) Assert.Equal("\u001b[" + pair.Item2 + "mfoo\u001b[39m", style.SetForeground(pair.Item1).Apply("foo"));
        Assert.Throws<ArgumentException>(() => style.SetForeground("undefined-color"));
    }
    [Fact] public void Background()
    {
        var style = new ConsoleFormatStyle();
        foreach (var pair in new[] { ("black", "40"), ("yellow", "43"), ("default", "49") }) Assert.Equal("\u001b[" + pair.Item2 + "mfoo\u001b[49m", style.SetBackground(pair.Item1).Apply("foo"));
        Assert.Throws<ArgumentException>(() => style.SetBackground("undefined-color"));
    }
    [Fact] public void StyleOptions()
    {
        var style = new ConsoleFormatStyle(); Assert.Equal("\u001b[7;8mfoo\u001b[27;28m", style.SetOptions(["reverse", "conceal"]).Apply("foo"));
        Assert.Equal("\u001b[7;8;1mfoo\u001b[27;28;22m", style.SetOption("bold").Apply("foo"));
        Assert.Equal("\u001b[8;1mfoo\u001b[28;22m", style.UnsetOption("reverse").Apply("foo"));
        Assert.Equal("\u001b[8;1mfoo\u001b[28;22m", style.SetOption("bold").Apply("foo"));
        Assert.Equal("\u001b[8mfoo\u001b[28m", style.UnsetOption("bold").Apply("foo"));
        Assert.Equal("foo", style.SetOptions(["bold", "bold"]).UnsetOption("bold").Apply("foo"));
        Assert.Equal("\u001b[1mfoo\u001b[22m", style.SetOptions(["bold"]).Apply("foo"));
        Assert.Contains("Invalid option specified: \"foo\"", Assert.Throws<ArgumentException>(() => style.SetOption("foo")).Message);
    }
    [Fact] public void InvalidValuesLeaveTheStyleUnchanged()
    {
        var style = new ConsoleFormatStyle("red", options: ["bold"]);
        foreach (Action setter in new Action[] { () => style.SetForeground("undefined-color"), () => style.SetBackground("undefined-color"), () => style.SetOption("foo"), () => style.SetOptions(["foo"]) }) Assert.Throws<ArgumentException>(setter);
        Assert.Equal("\u001b[31;1mfoo\u001b[39;22m", style.Apply("foo"));
        Assert.Equal("\u001b[31;1;4mfoo\u001b[39;22;24m", style.SetOption("underscore").Apply("foo"));
    }
    [Fact] public void Href() => Assert.Equal("\u001b]8;;idea://open/?file=/path/SomeFile.php&line=12\u001b\\some URL\u001b]8;;\u001b\\", new ConsoleFormatStyle(supportsHyperlinks: true).SetHref("idea://open/?file=/path/SomeFile.php&line=12").Apply("some URL"));
    [Fact] public void CloneAndConstructorOptionsRemainIndependent()
    {
        var options = new[] { "bold" }; var style = new ConsoleFormatStyle("red", options: options, supportsHyperlinks: true).SetHref("url"); options[0] = "bad";
        var before = style.Apply("text"); var clone = style.Clone(); Assert.Equal(before, clone.Apply("text"));
        clone.SetForeground("blue").UnsetOption("bold").SetHref("other"); Assert.Equal(before, style.Apply("text")); Assert.NotEqual(before, clone.Apply("text"));
    }
}
