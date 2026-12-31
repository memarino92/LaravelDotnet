using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringableSplittingTests
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stringable-splitting.json")));
        foreach (var row in fixture.RootElement.EnumerateArray())
            yield return [row.GetProperty("operation").GetString()!, $"{row.GetProperty("raw")}:{row.GetProperty("pattern")}:{row.GetProperty("limit")}:{row.GetProperty("flags")}", row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void SplittingMatchesThePinnedRuntime(string operation, string label, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var bytes = Convert.FromBase64String(row.GetProperty("raw").GetString()!);
        var text = new Stringable(bytes.AsSpan());
        var limit = row.GetProperty("limit").GetInt32();
        var flags = (StringSplitFlags)row.GetProperty("flags").GetInt32();
        var pattern = row.GetProperty("pattern");
        var delimiter = operation == "explode" ? Convert.FromBase64String(pattern.GetString()!) : [];
        IReadOnlyList<ByteStringSplitSegment> Raw()
        {
            if (operation == "regex") return text.SplitUtf8(pattern.GetString()!, limit, flags);
            var parts = operation == "explode" ? text.ExplodeUtf8(delimiter, limit) : text.ChunkUtf8(pattern.GetInt64());
            var offset = 0;
            return parts.Select(part =>
            {
                var result = new ByteStringSplitSegment(part, offset);
                offset += part.Length + (operation == "explode" ? delimiter.Length : 0);
                return result;
            }).ToArray();
        }
        Collection Public() => operation switch
        {
            "explode" => text.Explode(Utf8.GetString(delimiter), limit),
            "chunk" => text.Split(pattern.GetInt64()),
            _ => text.Split(pattern.GetString()!, limit, flags)
        };
        if (row.GetProperty("error").ValueKind != JsonValueKind.Null)
        {
            Assert.ThrowsAny<ArgumentException>(() => Raw());
            Assert.ThrowsAny<ArgumentException>(() => Public());
            return;
        }
        var expected = row.GetProperty("result").EnumerateArray().ToArray();
        var actual = Raw();
        Assert.True(expected.Length == actual.Count, $"{label}: expected {expected.Length} segments, received {actual.Count}: {string.Join(';', actual.Select(part => $"{Convert.ToBase64String(part.Value)}@{part.Offset}"))}.");
        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(Convert.FromBase64String(expected[index][0].GetString()!), actual[index].Value);
            Assert.Equal(expected[index][1].GetInt32(), actual[index].Offset);
        }
        Assert.Equal(bytes, text.ToBytes());
        if (operation == "explode" && !IsUtf8(delimiter)) return;
        if (actual.Any(part => !IsUtf8(part.Value)))
        {
            Assert.Throws<DecoderFallbackException>(() => Public());
            return;
        }
        var values = Public().All().Values.ToArray();
        Assert.Equal(expected.Length, values.Length);
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index];
            if (operation == "regex" && !row.GetProperty("numeric").GetBoolean() && flags.HasFlag(StringSplitFlags.OffsetCapture))
            {
                var segment = Assert.IsType<StringSplitSegment>(value);
                Assert.Equal(actual[index].Offset, segment.Offset);
                value = segment.Value;
            }
            Assert.Equal(Utf8.GetString(actual[index].Value), Assert.IsType<string>(value));
        }
    }

    private static bool IsUtf8(byte[] bytes)
    {
        try { _ = Utf8.GetString(bytes); return true; }
        catch (DecoderFallbackException) { return false; }
    }

    [Fact]
    public void SplitPartsAreIndependentAndOffsetsCountBytes()
    {
        var original = Str.Of("é,x");
        var raw = original.SplitUtf8("/(,)/", flags: StringSplitFlags.DelimiterCapture);
        Assert.Equal(new[] { 0, 2, 3 }, raw.Select(part => part.Offset));
        raw[0].Value[0] = 0;
        Assert.Equal("é,x", original.Value());
        Assert.Equal(new[] { "é", ",", "x" }, original.Split("/(,)/", flags: StringSplitFlags.DelimiterCapture).All().Values);
        Assert.Equal(new[] { "é,", "x" }, original.Split(2).All().Values);
        Assert.Equal(new[] { "é,x" }, original.Split(int.MaxValue).All().Values);
        Assert.Throws<ArgumentOutOfRangeException>(() => original.Split(long.MaxValue));
        Assert.Empty(original.Split("02"));
        Assert.Throws<ArgumentOutOfRangeException>(() => original.Split(0));
        Assert.Throws<ArgumentException>(() => original.Explode(""));
        Assert.Equal(new[] { "", "x" }, original.Explode("é,").All().Values);
        Assert.Empty(Str.Of("x").Explode(",", -1));
        Assert.Equal("é,x", original.Value());
    }
}
