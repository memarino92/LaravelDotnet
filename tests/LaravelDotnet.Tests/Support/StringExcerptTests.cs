using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringExcerptTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-excerpts.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedExcerpts(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        Assert.Equal(row.GetProperty("expected").GetString(), Str.Excerpt(row.GetProperty("text").GetString(), row.GetProperty("phrase").GetString(), row.GetProperty("radius").GetInt32(), row.GetProperty("omission").GetString()));
    }
    [Fact]
    public void ExcerptsPreserveMatchedCaseAndTreatThePhraseAsLiteralText()
    {
        Assert.Equal("...B...", Str.Excerpt("axcBdef", "b", radius: 0));
        Assert.Equal("...[/]...", Str.Excerpt("prefix[/]suffix", "[/]", radius: 0));
        Assert.Equal("😀A", Str.Excerpt("😀A", "a", radius: 1));
        Assert.Equal("", Str.Excerpt(null));
        Assert.Equal("foo...", Str.Excerpt("foo bar", "foo", radius: 0, omission: null));
        Assert.Null(Str.Excerpt("\ud800", "a"));
    }
}
