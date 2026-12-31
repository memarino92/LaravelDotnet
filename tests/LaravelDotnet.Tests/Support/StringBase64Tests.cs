using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringBase64Tests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-base64.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedBase64(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var input = Convert.FromBase64String(row.GetProperty("input").GetString()!);
        if (row.GetProperty("method").GetString() == "toBase64")
        {
            Assert.Equal(row.GetProperty("expected").GetString(), Str.ToBase64(input));
            return;
        }
        var expected = row.GetProperty("expected");
        var actual = Str.FromBase64(input, row.GetProperty("strict").GetBoolean());
        if (expected.ValueKind == JsonValueKind.Null) Assert.Null(actual);
        else Assert.Equal(Convert.FromBase64String(expected.GetString()!), actual);
    }
    [Fact]
    public void StringEncodingAndBinaryRoundTripsStayLossless()
    {
        var bytes = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
        Assert.Equal(bytes, Str.FromBase64(Str.ToBase64(bytes), strict: true));
        Assert.Equal(Encoding.UTF8.GetBytes("😀 Laravel"), Str.FromBase64(Str.ToBase64("😀 Laravel"), strict: true));
        Assert.Empty(Str.FromBase64("", strict: true)!);
        Assert.Null(Str.FromBase64("A", strict: true));
        Assert.Empty(Str.FromBase64("A")!);
        Assert.Equal("f"u8.ToArray(), Str.FromBase64("Zg", strict: true));
        Assert.Throws<ArgumentNullException>(() => Str.ToBase64((string)null!));
        Assert.Throws<ArgumentNullException>(() => Str.FromBase64((string)null!));
    }
}
