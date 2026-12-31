using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class DistinctCaseFoldTests
{
    private static JsonDocument Metadata()
    {
        using var stream = typeof(JsonValidator).Assembly.GetManifestResourceStream("LaravelDotnet.Support.DistinctCaseFold")!;
        return JsonDocument.Parse(stream);
    }

    [Fact]
    public void EveryUnicodeScalarMatchesThePinnedRuntimeFingerprint()
    {
        using var metadata = Metadata();
        Assert.Equal("10.44 2024-06-07", metadata.RootElement.GetProperty("pcre").GetString());
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> bytes = stackalloc byte[4];
        var count = 0;
        for (var code = 0; code <= 0x10ffff; code++)
        {
            if (code is >= 0xd800 and <= 0xdfff) continue;
            BinaryPrimitives.WriteInt32LittleEndian(bytes, UnicodeSimpleCaseFold.CanonicalScalar(code));
            hash.AppendData(bytes); count++;
        }
        Assert.Equal(1112064, count);
        Assert.Equal("23f46c1f276f55dc9b41060a5ee016c972e09cbb5bd492344dc4e610e6351c29", Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    [Fact]
    public void AllObservedCasePairsAreDuplicatesThroughThePublicValidator()
    {
        using var metadata = Metadata();
        var validator = new JsonValidator(new Dictionary<string, string> { ["items.*"] = "distinct:ignore_case" });
        var count = 0;
        foreach (var edge in metadata.RootElement.GetProperty("edges").EnumerateArray())
        {
            var first = char.ConvertFromUtf32(edge[0].GetInt32()); var second = char.ConvertFromUtf32(edge[1].GetInt32());
            var input = JsonSerializer.SerializeToElement(new { items = new[] { first, second } });
            Assert.Equal(new[] { "items.0", "items.1" }, validator.Validate(input).Keys); count++;
        }
        Assert.Equal(1454, count);
    }

    [Fact]
    public void OriginalRuntimeProbesPreserveAnchorsLiteralTextAndMixedTypes()
    {
        using var metadata = Metadata();
        var validator = new JsonValidator(new Dictionary<string, string> { ["items.*"] = "distinct:ignore_case" });
        foreach (var row in metadata.RootElement.GetProperty("probes").EnumerateArray())
        {
            var input = JsonSerializer.SerializeToElement(new Dictionary<string, JsonElement> { ["items"] = row.GetProperty("values") });
            Assert.Equal(row.GetProperty("errors").EnumerateArray().Select(key => key.GetString()), validator.Validate(input).Keys);
        }
    }

    [Fact]
    public void MalformedNativeUtf16IsNotEligibleForCaseFolding()
    {
        Assert.False(UnicodeSimpleCaseFold.TryFold("bad" + (char)0xdce9, out _));
        Assert.False(UnicodeSimpleCaseFold.TryFold(((char)0xd800).ToString(), out _));
        Assert.True(UnicodeSimpleCaseFold.TryFold("A", out var pattern));
        Assert.False(UnicodeSimpleCaseFold.MatchesFoldedLiteral(pattern, "a" + (char)0xdce9));
    }
}
