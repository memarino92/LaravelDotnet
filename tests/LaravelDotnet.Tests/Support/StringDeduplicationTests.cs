using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringDeduplicationTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-deduplication.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedDeduplication(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var text = row.GetProperty("text").GetString()!;
        var characters = row.GetProperty("characters");
        var actual = characters.ValueKind == JsonValueKind.Array
            ? Str.Deduplicate(text, characters.EnumerateArray().Select(value => value.GetString()!))
            : Str.Deduplicate(text, characters.GetString()!);
        Assert.Equal(row.GetProperty("expected").GetString(), actual);
    }
    [Fact]
    public void DeduplicationValidatesTermsAndEnumeratesThemOnce()
    {
        var visits = 0;
        IEnumerable<string> Terms() { visits++; yield return " "; yield return "a"; }
        Assert.Equal(" a ", Str.Deduplicate(" aaa  ", Terms()));
        Assert.Equal(1, visits);
        Assert.Equal(" unchanged  ", Str.Deduplicate(" unchanged  ", Array.Empty<string>()));
        Assert.Throws<ArgumentNullException>(() => Str.Deduplicate(null!));
        Assert.Throws<ArgumentNullException>(() => Str.Deduplicate("value", (string)null!));
        Assert.Throws<ArgumentException>(() => Str.Deduplicate("value", ""));
        Assert.Throws<ArgumentException>(() => Str.Deduplicate("\ud800", "a"));
    }
}
