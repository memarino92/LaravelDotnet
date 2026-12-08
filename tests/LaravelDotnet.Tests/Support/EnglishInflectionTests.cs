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
    [InlineData("children", "child")]
    [InlineData("mice", "mouse")]
    [InlineData("Laracons", "Laracon")]
    [InlineData("CHILDREN", "CHILD")]
    [InlineData("People", "Person")]
    [InlineData("foo-bars", "foo-bar")]
    public void PreservesLaravelsCaseConventions(string plural, string singular) =>
        Assert.Equal(singular, Str.Singular(plural));
}
