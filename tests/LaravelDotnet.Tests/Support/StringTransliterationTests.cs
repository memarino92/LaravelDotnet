using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringTransliterationTests
{
    [Fact]
    public void OrderedReferenceCallsPreserveStrictTransformsRawBytesAndWarmReplacements()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-transliteration.json")));
        var index = 0;
        var utf8 = new UTF8Encoding(false, true);
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var raw = row.GetProperty("raw");
            var input = raw.ValueKind == JsonValueKind.Null ? [] : Convert.FromBase64String(raw.GetString()!);
            var unknown = row.GetProperty("unknown");
            var replacement = unknown.ValueKind == JsonValueKind.Null ? null : Convert.FromBase64String(unknown.GetString()!);
            var strict = row.GetProperty("strict").GetBoolean();
            var actual = row.GetProperty("api").GetString() == "text"
                ? utf8.GetBytes(Str.Transliterate(raw.ValueKind == JsonValueKind.Null ? null : utf8.GetString(input), replacement is null ? null : utf8.GetString(replacement), strict))
                : Str.TransliterateUtf8(input, replacement, strict);
            var expected = Convert.FromBase64String(row.GetProperty("result").GetString()!);
            Assert.True(expected.SequenceEqual(actual), $"Transliteration case {index}: expected {Convert.ToHexString(expected)}, actual {Convert.ToHexString(actual)}.");
            index++;
        }
        Assert.True(index > 20000);
    }
    [Fact]
    public void StrictTransformsExpandBuffersAndFluentResultsOwnTheirBytes()
    {
        Assert.Equal("zhong wen", Str.Transliterate("中文", strict: true));
        Assert.Equal(new string('a', 4096), Str.Transliterate(new string('ⓐ', 4096), strict: true));
        Assert.Equal(string.Concat(Enumerable.Repeat("zhong ", 512)), Str.Transliterate(string.Concat(Enumerable.Repeat("中 ", 512)), strict: true));
        var original = Str.Of("🎂🚧🏆");
        var transformed = original.Transliterate("H");
        Assert.Equal("HHH", transformed.Value());
        Assert.NotSame(original, transformed);
        Assert.Equal("🎂🚧🏆", original.Value());
        Assert.Throws<EncoderFallbackException>(() => Str.Transliterate("\ud800"));
        Assert.Throws<EncoderFallbackException>(() => Str.Transliterate("x", "\ud800"));
        Assert.Equal("?", Encoding.UTF8.GetString(Str.TransliterateUtf8("🎂"u8)));
        var raw = original.Transliterate(new byte[] { 0xff }.AsSpan());
        Assert.Equal(new byte[] { 0xff, 0xff, 0xff }, raw.ToBytes());
        Assert.Throws<DecoderFallbackException>(() => raw.Value());
    }
    [Fact]
    public async Task ReplacementCachesRemainWithinTheirLogicalExecutionFlow()
    {
        var first = await Task.Run(() => (Str.Transliterate("🎂", "ü-flow"), Str.Transliterate("🎂", "ü-flow")));
        Assert.Equal(("ü-flow", "u-flow"), first);
        Assert.Equal("ü-flow", await Task.Run(() => Str.Transliterate("🎂", "ü-flow")));
        var transforms = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => Str.Transliterate("中文", strict: true))));
        Assert.All(transforms, result => Assert.Equal("zhong wen", result));
    }
}
