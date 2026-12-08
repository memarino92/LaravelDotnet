using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class EnglishInflectionTests
{
    public static IEnumerable<object[]> Words()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "english-inflection-cases.json")));
        foreach (var row in document.RootElement.EnumerateArray())
            yield return [row[0].GetString()!, row[1].GetString()!];
    }

    [Theory]
    [MemberData(nameof(Words))]
    public void MatchesDoctrineEnglishProvider(string singular, string plural) =>
        Assert.Equal(singular, Str.Singular(plural));

    [Theory]
    [MemberData(nameof(Words))]
    public void MatchesDoctrinePluralForms(string singular, string plural) =>
        Assert.Equal(plural, Str.Plural(singular));

    // SupportStrTest::testPlural, testPluralPascal and testPluralStudly.
    [Fact]
    public void FormatsCountsAndInflectsTheLastPascalCaseWord()
    {
        Assert.Equal("Laracon", Str.Plural("Laracon", 1));
        Assert.Equal("Laracon", Str.Plural("Laracon", new[] { 2025 }));
        Assert.Equal("Laracons", Str.Plural("Laracon", 3));
        Assert.Equal("Laracons", Str.Plural("Laracon", new[] { 2024, 2025 }));
        Assert.Equal("1 Laracon", Str.Plural("Laracon", 1, prependCount: true));
        Assert.Equal("1 Laracon", Str.Plural("Laracon", new[] { 2025 }, prependCount: true));
        Assert.Equal("1,000 Laracons", Str.Plural("Laracon", 1000, prependCount: true));
        Assert.Equal("2 Laracons", Str.Plural("Laracon", new[] { 2024, 2025 }, prependCount: true));
        Assert.Equal("child", Str.Plural("child", -1));
        Assert.Equal("UserGroups", Str.PluralPascal("UserGroup", Array.Empty<int>()));
        Assert.Equal("UserGroup", Str.PluralPascal("UserGroup", 1));
        Assert.Equal("ProductCategories", Str.PluralPascal("ProductCategory"));
        Assert.Equal("VerifiedHumans", Str.PluralStudly("VerifiedHuman"));
        Assert.Equal("UserFeedback", Str.PluralStudly("UserFeedback"));
        Assert.Equal("VerifiedHuman", Str.PluralStudly("VerifiedHuman", 1));
    }

    [Theory]
    [InlineData("RELATED")]
    [InlineData("recommended")]
    [InlineData("jump!")]
    [InlineData("child🙂")]
    public void PreservesUncountableWordsAndUnmatchedSuffixes(string word) =>
        Assert.Equal(word, Str.Plural(word));

    [Theory]
    [InlineData("children", "child")]
    [InlineData("mice", "mouse")]
    [InlineData("Laracons", "Laracon")]
    [InlineData("CHILDREN", "CHILD")]
    [InlineData("People", "Person")]
    [InlineData("foo-bars", "foo-bar")]
    public void PreservesLaravelsCaseConventions(string plural, string singular) =>
        Assert.Equal(singular, Str.Singular(plural));
}
