using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringWordInitialsTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-word-initials.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            yield return [row.GetProperty("method").GetString()!, row.GetProperty("text").GetString()!, row.GetProperty("capitalize").GetBoolean(), row.GetProperty("separators").GetString()!, row.GetProperty("expected").GetString()!];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedWordInitials(string method, string text, bool capitalize, string separators, string expected) => Assert.Equal(expected, method switch
    {
        "initials" => Str.Initials(text, capitalize), "ucwords" => Str.Ucwords(text, separators),
        _ => throw new InvalidOperationException($"Unported word-initial method {method}.")
    });

    [Fact]
    public void FirstTitleCasingAndWordUppercasingRemainDistinct()
    {
        Assert.Equal("Sseta", Str.Ucfirst("ßeta"));
        Assert.Equal("SSeta", Str.Ucwords("ßeta"));
        Assert.Equal("SSFFI", Str.Initials("ßeta ﬃrst", capitalize: true));
        Assert.Equal("AaA", Str.Ucwords("aaa", "a"));
        Assert.Throws<ArgumentNullException>(() => Str.Initials(null!));
        Assert.Throws<ArgumentNullException>(() => Str.Ucwords(null!));
        Assert.Throws<ArgumentNullException>(() => Str.Ucwords("value", null!));
        Assert.Throws<ArgumentException>(() => Str.Ucwords("value", ""));
    }
}
