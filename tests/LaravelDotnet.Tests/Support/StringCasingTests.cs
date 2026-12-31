using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringCasingTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-casing.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            yield return [row.GetProperty("method").GetString()!, row.GetProperty("text").GetString()!, row.GetProperty("expected").GetString()!];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedStringCasing(string method, string text, string expected) => Assert.Equal(expected, method switch
    {
        "lower" => Str.Lower(text), "upper" => Str.Upper(text), "lcfirst" => Str.Lcfirst(text), "ucfirst" => Str.Ucfirst(text),
        _ => throw new InvalidOperationException($"Unported casing operation {method}.")
    });

    [Fact]
    public void EveryUnicodeScalarMatchesThePinnedRuntimeDigest()
    {
        using var source = typeof(Str).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UnicodeCasing")!;
        using var reference = JsonDocument.Parse(source);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var wordDigest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var titleDigest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var splitDigest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var modeDigest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var modes = Enum.GetValues<StringCaseMode>();
        var count = 0;
        for (var code = 0; code <= 0x10ffff; code++)
        {
            if (code is >= 0xd800 and <= 0xdfff) continue;
            var text = new Rune(code).ToString();
            digest.AppendData(Encoding.UTF8.GetBytes(Str.Lower(text) + "\0" + Str.Upper(text) + "\0" + Str.Lcfirst(text) + "\0" + Str.Ucfirst(text) + "\0" + Str.Lower("A" + text + "Σ") + "\0" + Str.Lower("AΣ" + text + "A") + "\0"));
            wordDigest.AppendData(Encoding.UTF8.GetBytes(Str.Ucwords(text) + "\0" + Str.Ucwords("a" + text + "a", "a") + "\0"));
            titleDigest.AppendData(Encoding.UTF8.GetBytes(Str.Title(text) + "\0" + Str.Title("a" + text + "A") + "\0" + Str.Title("Σ" + text + "Σ") + "\0"));
            splitDigest.AppendData(Encoding.UTF8.GetBytes(string.Join('\0', Str.UcSplit("a" + text)) + "\0"));
            foreach (var mode in modes)
                modeDigest.AppendData(Encoding.UTF8.GetBytes(Str.ConvertCase(text, mode) + "\0" + Str.ConvertCase("a" + text + "Σ", mode) + "\0"));
            count++;
        }
        Assert.Equal(reference.RootElement.GetProperty("scalarCount").GetInt32(), count);
        Assert.Equal(reference.RootElement.GetProperty("sha256").GetString(), Convert.ToHexStringLower(digest.GetHashAndReset()));
        Assert.Equal(reference.RootElement.GetProperty("wordSha256").GetString(), Convert.ToHexStringLower(wordDigest.GetHashAndReset()));
        Assert.Equal(reference.RootElement.GetProperty("titleSha256").GetString(), Convert.ToHexStringLower(titleDigest.GetHashAndReset()));
        Assert.Equal(reference.RootElement.GetProperty("splitSha256").GetString(), Convert.ToHexStringLower(splitDigest.GetHashAndReset()));
        Assert.Equal(reference.RootElement.GetProperty("modeSha256").GetString(), Convert.ToHexStringLower(modeDigest.GetHashAndReset()));
    }

    [Fact]
    public void CasingIsCultureIndependentAndFirstOperationsLeaveTheTailUntouched()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            Assert.Equal("i", Str.Lower("I"));
            Assert.Equal("I", Str.Upper("i"));
            Assert.Equal("Sstraße", Str.Ucfirst("ßtraße"));
            Assert.Equal("σΟΣ", Str.Lcfirst("ΣΟΣ"));
            Assert.Equal("i\u0307STANBUL", Str.Lcfirst("İSTANBUL"));
        }
        finally { CultureInfo.CurrentCulture = previous; }
        Assert.Throws<ArgumentNullException>(() => Str.Lower(null!));
        Assert.Throws<ArgumentNullException>(() => Str.Upper(null!));
    }
}
