using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringAsciiTests
{
    [Fact]
    public void StringInputsRejectUnpairedSurrogatesAndByteResultsAreOwned()
    {
        Assert.Throws<EncoderFallbackException>(() => Str.Ascii("\ud800"));
        var input = new byte[] { 0xc3, 0xbc };
        var result = Str.AsciiUtf8(input);
        result[0] = 0;
        Assert.Equal(new byte[] { 0xc3, 0xbc }, input);
        Assert.Equal("u", new Stringable(input.AsSpan()).Ascii().Value());
    }
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-ascii.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void AsciiPreservesPinnedLocaleMappingsAndByteCleaning(int index, string json)
    {
        Assert.True(index >= 0);
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var raw = row.GetProperty("raw");
        var input = raw.ValueKind == JsonValueKind.Null ? [] : Convert.FromBase64String(raw.GetString()!);
        var language = row.GetProperty("language").GetString()!;
        var expected = Convert.FromBase64String(row.GetProperty("result").GetString()!);
        Assert.Equal(expected, Str.AsciiUtf8(input, language));
        var value = new Stringable(input.AsSpan());
        var result = value.Ascii(language);
        Assert.NotSame(value, result);
        Assert.Equal(expected, result.ToBytes());
        Assert.Equal(input, value.ToBytes());
        string text;
        try { text = new UTF8Encoding(false, true).GetString(input); }
        catch (DecoderFallbackException) { return; }
        Assert.Equal(Encoding.ASCII.GetString(expected), Str.Ascii(raw.ValueKind == JsonValueKind.Null ? null : text, language));
    }
}
