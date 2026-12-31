using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringHashingTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-hashing.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void DigestsMatchPinnedLaravel(string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var input = Convert.FromBase64String(row.GetProperty("raw").GetString()!);
        var text = new Stringable(input.AsSpan());
        var algorithm = row.GetProperty("algorithm").GetString()!;
        if (row.TryGetProperty("error", out _)) { Assert.Throws<ArgumentException>(() => text.Hash(algorithm)); return; }
        var result = text.Hash(algorithm);
        Assert.NotSame(text, result); Assert.Equal(input, text.ToBytes());
        Assert.True(row.GetProperty("result").GetString() == result.Value(), JsonSerializer.Serialize(new { algorithm, expected = row.GetProperty("result").GetString(), actual = result.Value() }));
    }
    [Fact]
    public void HashingPreservesRawInputAndTheSubclassFactory()
    {
        var input = new byte[] { 0xff, 0, 0xc0, 0x80 };
        var original = new DerivedStringable(input);
        var digest = Assert.IsType<DerivedStringable>(original.Hash("SHA256"));
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(input)), digest.Value());
        Assert.Equal(input, original.ToBytes());
        original[0] = 0;
        Assert.NotEqual(original.Hash("sha256").Value(), digest.Value());
        Assert.Throws<ArgumentNullException>(() => original.Hash(null!));
    }
    [Fact]
    public async Task IndependentHashCallsCanRunConcurrently()
    {
        var expected = Str.Of("foo").Hash("gost-crypto").Value();
        var tasks = Enumerable.Range(0, 32).Select(_ => Task.Run(() => Str.Of("foo").Hash("gost-crypto").Value()));
        Assert.All(await Task.WhenAll(tasks), result => Assert.Equal(expected, result));
    }
    private sealed class DerivedStringable(ReadOnlySpan<byte> value) : Stringable(value)
    {
        protected override Stringable New(ReadOnlySpan<byte> value) => new DerivedStringable(value);
    }
}
