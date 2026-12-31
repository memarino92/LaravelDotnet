using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringTitlesTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-titles.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            yield return [row.GetProperty("method").GetString()!, row.GetProperty("text").GetString()!, row.GetProperty("expected").GetString()!];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedTitles(string method, string text, string expected) => Assert.Equal(expected, method switch
    {
        "title" => Str.Title(text), "headline" => Str.Headline(text), _ => throw new InvalidOperationException($"Unported title method {method}.")
    });
    [Fact]
    public void TitleResetsAfterNumbersButKeepsCaseIgnorableCharactersInsideWords()
    {
        Assert.Equal("Foo1Bar Can't", Str.Title("FOO1BAR CAN'T"));
        Assert.Equal("Foo Bar", Str.Headline("foo_0_bar"));
        Assert.Throws<ArgumentNullException>(() => Str.Title(null!));
        Assert.Throws<ArgumentNullException>(() => Str.Headline(null!));
    }
}
