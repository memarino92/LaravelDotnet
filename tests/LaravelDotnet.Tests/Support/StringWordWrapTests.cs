using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringWordWrapTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-word-wrap.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedWordWrapping(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        string Run() => Str.WordWrap(row.GetProperty("text").GetString()!, row.GetProperty("width").GetInt32(), row.GetProperty("break").GetString()!, row.GetProperty("cut").GetBoolean());
        if (row.TryGetProperty("error", out var error)) { Assert.Equal("ValueError", error.GetString()); Assert.Throws<ArgumentException>(Run); return; }
        Assert.Equal(row.GetProperty("expected").GetString(), Run());
    }
    [Fact]
    public void WrappingPreservesUnicodeScalarsAndLiteralBreakMarkers()
    {
        Assert.Equal("😀😀\n😀😀", Str.WordWrap("😀😀😀😀", 2, cutLongWords: true));
        Assert.Equal("éA\u001aBé", Str.WordWrap("é é", 1, "A\u001aB"));
        Assert.Equal("", Str.WordWrap("", 0, "", cutLongWords: true));
        Assert.Throws<ArgumentNullException>(() => Str.WordWrap(null!));
        Assert.Throws<ArgumentNullException>(() => Str.WordWrap("value", lineBreak: null!));
    }
}
