using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringTrimmingTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = OpenFixture();
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    private static JsonDocument OpenFixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-trimming.json")));
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedTrimming(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var text = Convert.FromBase64String(row.GetProperty("text").GetString()!);
        var encodedCharacters = row.GetProperty("characters").GetString();
        var characters = encodedCharacters is null ? null : Convert.FromBase64String(encodedCharacters);
        byte[] Run() => (row.GetProperty("method").GetString(), characters) switch
        {
            ("trim", null) => Str.TrimUtf8(text), ("ltrim", null) => Str.LtrimUtf8(text), ("rtrim", null) => Str.RtrimUtf8(text),
            ("trim", _) => Str.TrimUtf8(text, characters), ("ltrim", _) => Str.LtrimUtf8(text, characters), ("rtrim", _) => Str.RtrimUtf8(text, characters),
            _ => throw new InvalidOperationException("Unported trim method.")
        };
        if (row.TryGetProperty("error", out var error)) { Assert.Equal("InvalidCharacterRange", error.GetString()); Assert.Throws<ArgumentException>(Run); return; }
        Assert.Equal(Convert.FromBase64String(row.GetProperty("expected").GetString()!), Run());
    }
    [Fact]
    public void EveryUnicodeScalarMatchesThePinnedDefaultTrimDigest()
    {
        using var fixture = OpenFixture();
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var count = 0;
        for (var code = 0; code <= 0x10ffff; code++)
        {
            if (code is >= 0xd800 and <= 0xdfff) continue;
            var value = new Rune(code).ToString();
            digest.AppendData(Encoding.UTF8.GetBytes(Str.Trim(value) + "\0" + Str.Ltrim(value) + "\0" + Str.Rtrim(value) + "\0"));
            count++;
        }
        Assert.Equal(fixture.RootElement.GetProperty("scalarCount").GetInt32(), count);
        Assert.Equal(fixture.RootElement.GetProperty("sha256").GetString(), Convert.ToHexStringLower(digest.GetHashAndReset()));
    }
    [Fact]
    public void StringTrimmingUsesUnicodeDefaultsAndExplicitByteMasks()
    {
        Assert.Equal("foo", Str.Trim("\u200b foo \ufeff"));
        Assert.Equal("foo ", Str.Ltrim(" foo "));
        Assert.Equal(" foo", Str.Rtrim(" foo "));
        Assert.Equal(" foo ", Str.Trim(" foo ", ""));
        Assert.Equal("123", Str.Trim("abc123abc", "a..z"));
        Assert.Equal(new byte[] { 0xc3 }, Str.TrimUtf8("é"u8, "©"u8));
        Assert.Throws<DecoderFallbackException>(() => Str.Trim("é", "©"));
        Assert.Equal("\u00a0\ud800\u00a0", Str.Trim(" \u00a0\ud800\u00a0 "));
        Assert.Throws<ArgumentNullException>(() => Str.Trim(null!));
        Assert.Throws<ArgumentException>(() => Str.Trim("value", "z..a"));
    }
}
