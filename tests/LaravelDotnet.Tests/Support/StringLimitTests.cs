using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringLimitTests
{
    public static IEnumerable<object[]> ReferenceCases() => Rows("cases");
    public static IEnumerable<object[]> MarkupCases() => Rows("markup");
    private static IEnumerable<object[]> Rows(string property)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-limit.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty(property).EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedLimits(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        string Run() => Str.Limit(row.GetProperty("text").GetString()!, row.GetProperty("limit").GetInt32(), row.GetProperty("end").GetString(), row.GetProperty("preserveWords").GetBoolean());
        if (row.TryGetProperty("error", out var error)) { Assert.Equal("ValueError", error.GetString()); Assert.Throws<ArgumentOutOfRangeException>(Run); return; }
        Assert.Equal(row.GetProperty("expected").GetString(), Run());
    }
    [Theory]
    [MemberData(nameof(MarkupCases))]
    public void MarkupCleanupMatchesThePinnedRuntime(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        Assert.Equal(fixture.RootElement.GetProperty("expected").GetString(), PhpMarkupText.Strip(fixture.RootElement.GetProperty("text").GetString()!));
    }
    [Fact]
    public void EveryUnicodeScalarHasThePinnedWidthThroughThePublicLimitApi()
    {
        using var source = typeof(Str).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UnicodeTextWidth")!;
        using var reference = JsonDocument.Parse(source);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var count = 0;
        Span<byte> width = stackalloc byte[1];
        for (var code = 0; code <= 0x10ffff; code++)
        {
            if (code is >= 0xd800 and <= 0xdfff) continue;
            var text = new Rune(code).ToString();
            var limited = Str.Limit(text, 1, "");
            width[0] = limited == text ? (byte)1 : limited.Length == 0 ? (byte)2 : throw new InvalidOperationException($"Invalid scalar limit at {code:X}.");
            digest.AppendData(width);
            count++;
        }
        Assert.Equal(reference.RootElement.GetProperty("scalarCount").GetInt32(), count);
        Assert.Equal(reference.RootElement.GetProperty("sha256").GetString(), Convert.ToHexStringLower(digest.GetHashAndReset()));
        Assert.Equal("<b>x</b>", Str.Limit("<b>x</b>", 100, preserveWords: true));
        Assert.Equal("a", Str.Limit("abc", 1, null));
        Assert.Throws<ArgumentNullException>(() => Str.Limit(null!));
    }
}
