using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringNamingTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-naming.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            yield return [row.GetProperty("method").GetString()!, row.GetProperty("text").GetString()!, row.GetProperty("normalize").GetBoolean(), row.GetProperty("delimiter").GetString()!, row.GetProperty("expected").GetString()!];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedNamingOperations(string method, string text, bool normalize, string delimiter, string expected) => Assert.Equal(expected, method switch
    {
        "studly" => Str.Studly(text, normalize), "pascal" => Str.Pascal(text, normalize), "camel" => Str.Camel(text),
        "snake" => Str.Snake(text, delimiter), "kebab" => Str.Kebab(text),
        _ => throw new InvalidOperationException($"Unported naming method {method}.")
    });

    [Fact]
    public void NormalizationAndDelimitersDoNotContaminateSubsequentCalls()
    {
        Assert.Equal("ALLCAPS", Str.Studly("ALL_CAPS"));
        Assert.Equal("AllCaps", Str.Studly("ALL_CAPS", normalize: true));
        Assert.Equal("ALLCAPS", Str.Studly("ALL_CAPS"));
        Assert.Equal("foo__bar", Str.Snake("FooBar", "__"));
        Assert.Equal("foo_bar", Str.Snake("FooBar"));
        Assert.Throws<ArgumentNullException>(() => Str.Studly(null!));
        Assert.Throws<ArgumentNullException>(() => Str.Snake("value", null!));
    }
}
