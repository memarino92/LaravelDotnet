using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringSlugTests
{
    [Fact]
    public void DefaultDictionaryEmptyDictionaryAndTextBoundariesRemainDistinct()
    {
        Assert.Equal("user-at-host", Str.Slug("user@host"));
        Assert.Equal("userhost", Str.Slug("user@host", dictionary: Array.Empty<object>()));
        Assert.Throws<ArgumentException>(() => Str.Slug("x", dictionary: "invalid"));
        Assert.Throws<ArgumentException>(() => Str.Slug("x", dictionary: 1));
        Assert.Throws<EncoderFallbackException>(() => Str.Slug("\ud800"));
        Assert.Throws<EncoderFallbackException>(() => Str.Slug("x", "\ud800"));
        Assert.Throws<DecoderFallbackException>(() => Str.Slug("üéx", "é", null));
    }
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-slug.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static object? Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false,
        JsonValueKind.Number => value.TryGetInt64(out var integer) ? (object)integer : value.GetDouble(),
        _ => value.TryGetProperty("raw", out var raw) ? Convert.FromBase64String(raw.GetString()!) : value.GetProperty("array").EnumerateArray().Select(Value).ToArray()
    };
    [Theory]
    [MemberData(nameof(Cases))]
    public void SlugsPreservePinnedSeparatorsDictionaryOrderAndUnicode(int index, string json)
    {
        Assert.True(index >= 0);
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var raw = row.GetProperty("raw");
        var input = raw.ValueKind == JsonValueKind.Null ? [] : Convert.FromBase64String(raw.GetString()!);
        var operation = row.GetProperty("operation").GetString();
        if (operation == "isAscii") { Assert.Equal(row.GetProperty("result").GetBoolean(), Str.IsAscii(raw.ValueKind == JsonValueKind.Null ? null : Encoding.UTF8.GetString(input))); return; }
        var expected = Convert.FromBase64String(row.GetProperty("result").GetString()!);
        if (operation == "ascii") { Assert.Equal(expected, Str.AsciiUtf8(input)); return; }
        var separator = Convert.FromBase64String(row.GetProperty("separator").GetString()!);
        var language = row.GetProperty("language").GetString();
        var utf8 = new UTF8Encoding(false, true);
        var dictionary = row.GetProperty("dictionary").EnumerateArray().ToDictionary(entry => utf8.GetString(Convert.FromBase64String(entry.GetProperty("key").GetString()!)), entry => Value(entry.GetProperty("value")), StringComparer.Ordinal);
        Assert.Equal(expected, Str.SlugUtf8(input, separator, language, dictionary));
        var original = new Stringable(input.AsSpan());
        var slug = original.Slug(separator.AsSpan(), language, dictionary);
        Assert.NotSame(original, slug);
        Assert.Equal(expected, slug.ToBytes());
        Assert.Equal(input, original.ToBytes());
        string text; string delimiter; string result;
        try { text = utf8.GetString(input); delimiter = utf8.GetString(separator); }
        catch (DecoderFallbackException) { return; }
        try { result = utf8.GetString(expected); }
        catch (DecoderFallbackException) { Assert.Throws<DecoderFallbackException>(() => Str.Slug(text, delimiter, language, dictionary)); return; }
        Assert.Equal(result, Str.Slug(raw.ValueKind == JsonValueKind.Null ? null : text, delimiter, language, dictionary));
        Assert.Equal(expected, original.Slug(delimiter, language, dictionary).ToBytes());
    }
}
