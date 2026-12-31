using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringApaTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-apa.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            yield return [row.GetProperty("text").GetString()!, row.GetProperty("expected").GetString()!];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedApaTitles(string text, string expected) => Assert.Equal(expected, Str.Apa(text));

    [Fact]
    public void ApaUsesUppercaseExpansionAndPreservesOnlyPhpTrimBlankInputs()
    {
        Assert.Equal("SSeta FFIrst", Str.Apa("ßeta ﬃrst"));
        Assert.Equal(" \t\0", Str.Apa(" \t\0"));
        Assert.Equal("", Str.Apa("\u00a0"));
        Assert.Throws<ArgumentNullException>(() => Str.Apa(null!));
    }
}
