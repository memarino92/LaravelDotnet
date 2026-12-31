using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringWordCountTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-word-count.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedWordCounts(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var text = Convert.FromBase64String(row.GetProperty("text").GetString()!);
        var encodedCharacters = row.GetProperty("characters").GetString();
        var characters = encodedCharacters is null ? [] : Convert.FromBase64String(encodedCharacters);
        int Run() => Str.WordCount(text, characters);
        if (row.TryGetProperty("error", out var error)) { Assert.Equal("InvalidCharacterRange", error.GetString()); Assert.Throws<ArgumentException>(() => { Run(); }); return; }
        Assert.Equal(row.GetProperty("expected").GetInt32(), Run());
    }
    [Fact]
    public void StringCountsUseUtf8CharacterListsAndStayCultureIndependent()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            Assert.Equal(2, Str.WordCount("Hello, world!"));
            Assert.Equal(0, Str.WordCount("мама"));
            Assert.Equal(1, Str.WordCount("мама", "абвгдеёжзийклмнопрстуфхцчшщъыьэюя"));
            Assert.Equal(1, Str.WordCount("a1b2c", "0..9"));
            Assert.Equal(0, Str.WordCount("", ".."));
            Assert.Throws<ArgumentException>(() => Str.WordCount("value", "z..a"));
            Assert.Throws<ArgumentNullException>(() => Str.WordCount((string)null!));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }
}
