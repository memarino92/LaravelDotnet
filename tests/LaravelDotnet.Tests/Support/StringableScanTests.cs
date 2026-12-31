using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringableScanTests
{
    [Fact]
    public void TextBoundaryRejectsPartialCharactersAndRawCapturesOwnTheirBytes()
    {
        var value = Str.Of("é tail");
        Assert.Throws<DecoderFallbackException>(() => value.Scan("%c"));
        var bytes = Assert.IsType<byte[]>(Assert.Single(value.ScanUtf8("%c"u8)));
        Assert.Equal(new byte[] { 0xc3 }, bytes);
        bytes[0] = 0;
        Assert.Equal("é tail", value.Value());
        Assert.Equal(new byte[] { 0xc3 }, Assert.IsType<byte[]>(Assert.Single(value.ScanUtf8("%c"u8))));
        Assert.Equal(2L, new Stringable(new byte[] { 0xff, 0x20 }.AsSpan()).Scan("%*s %n").First());
    }
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stringable-scan.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void ScanningPreservesPinnedTypesBytesAndFloatBits(int index, string json)
    {
        Assert.True(index >= 0);
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var input = Convert.FromBase64String(row.GetProperty("input").GetString()!);
        var format = Convert.FromBase64String(row.GetProperty("format").GetString()!);
        var value = new Stringable(input.AsSpan());
        if (row.TryGetProperty("error", out _))
        {
            Assert.Throws<ArgumentException>(() => value.ScanUtf8(format));
            return;
        }
        var expected = row.GetProperty("result").EnumerateArray().ToArray();
        var actual = value.ScanUtf8(format).ToArray();
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            var item = expected[i];
            if (item.ValueKind == JsonValueKind.Null) Assert.Null(actual[i]);
            else if (item.ValueKind == JsonValueKind.Number) Assert.Equal(item.GetInt64(), Assert.IsType<long>(actual[i]));
            else if (item.TryGetProperty("bytes", out var bytes)) Assert.Equal(Convert.FromBase64String(bytes.GetString()!), Assert.IsType<byte[]>(actual[i]));
            else Assert.Equal(BinaryPrimitives.ReadInt64LittleEndian(Convert.FromHexString(item.GetProperty("bits").GetString()!)), BitConverter.DoubleToInt64Bits(Assert.IsType<double>(actual[i])));
        }
        Assert.Equal(input, value.ToBytes());
        var utf8 = new UTF8Encoding(false, true);
        string text;
        try { text = utf8.GetString(format); foreach (var item in actual.OfType<byte[]>()) _ = utf8.GetString(item); }
        catch (DecoderFallbackException) { return; }
        var strings = value.Scan(text).Select(entry => entry.Value).ToArray();
        Assert.Equal(actual.Select(item => item is byte[] bytes ? utf8.GetString(bytes) : item), strings);
    }
}
