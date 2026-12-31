using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringRegexTests
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-regex.json")));
        foreach (var original in fixture.RootElement.GetProperty("originals").EnumerateArray())
            foreach (var row in original.GetProperty("events").EnumerateArray())
                yield return [original.GetProperty("method").GetString()!, row.GetRawText()];
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            yield return [$"matrix:{index++}:{row.GetProperty("operation")}:{row.GetProperty("raw")}", row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void ExtractionAndPredicatesMatchThePinnedRuntime(string source, string json)
    {
        Assert.NotEmpty(source);
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var bytes = Convert.FromBase64String(row.GetProperty("raw").GetString()!);
        var facade = new Stringable(bytes.AsSpan());
        var patterns = row.GetProperty("patterns").EnumerateArray().Select(pattern => Utf8.GetString(Convert.FromBase64String(pattern.GetString()!))).ToArray();
        var operation = row.GetProperty("operation").GetString();
        if (operation == "isMatch")
        {
            object pattern = row.GetProperty("iterable").GetBoolean() ? patterns : patterns.Single();
            var expected = row.GetProperty("result").GetBoolean();
            Assert.Equal(expected, Str.IsMatchUtf8(pattern, bytes));
            Assert.Equal(expected, Str.IsMatch(pattern, bytes));
            Assert.Equal(expected, Str.IsMatch(pattern, facade));
            Assert.Equal(expected, facade.IsMatch(pattern));
            Assert.Equal(expected, facade.Test(pattern));
            return;
        }
        var expression = patterns.Single();
        if (operation == "match")
        {
            var expected = Convert.FromBase64String(row.GetProperty("result").GetString()!);
            Assert.Equal(expected, Str.MatchUtf8(expression, bytes));
            var result = facade.Match(expression);
            Assert.NotSame(facade, result);
            Assert.Equal(expected, result.ToBytes());
            if (IsUtf8(bytes))
            {
                if (IsUtf8(expected)) Assert.Equal(Utf8.GetString(expected), Str.Match(expression, Utf8.GetString(bytes)));
                else Assert.Throws<DecoderFallbackException>(() => Str.Match(expression, Utf8.GetString(bytes)));
            }
        }
        else
        {
            var expected = row.GetProperty("result").EnumerateArray().Select(part => Convert.FromBase64String(part.GetString()!)).ToArray();
            Compare(expected, Str.MatchAllUtf8(expression, bytes));
            Compare(expected, facade.MatchAllUtf8(expression));
            if (expected.All(IsUtf8))
            {
                Assert.Equal(expected.Select(part => Utf8.GetString(part)), facade.MatchAll(expression).All().Values.Cast<string>());
                if (IsUtf8(bytes)) Assert.Equal(expected.Select(part => Utf8.GetString(part)), Str.MatchAll(expression, Utf8.GetString(bytes)).All().Values.Cast<string>());
            }
            else
            {
                Assert.Throws<DecoderFallbackException>(() => facade.MatchAll(expression));
                if (IsUtf8(bytes)) Assert.Throws<DecoderFallbackException>(() => Str.MatchAll(expression, Utf8.GetString(bytes)));
            }
        }
        Assert.Equal(bytes, facade.ToBytes());
    }

    private static void Compare(byte[][] expected, IReadOnlyList<byte[]> actual)
    {
        Assert.Equal(expected.Length, actual.Count);
        for (var index = 0; index < expected.Length; index++) Assert.Equal(expected[index], actual[index]);
    }

    private static bool IsUtf8(byte[] bytes)
    {
        try { _ = Utf8.GetString(bytes); return true; }
        catch (DecoderFallbackException) { return false; }
    }

    [Fact]
    public void FirstCaptureFallbackAndSubclassFactoriesRemainObservable()
    {
        Assert.Equal("a", Str.Match("/a(b)?/", "a"));
        Assert.Equal(new[] { "" }, Str.MatchAll("/a(b)?/", "a").All().Values);
        Assert.Equal("", Str.Match("/(x)|(a)/", "a"));
        Assert.True(Str.IsMatch("/(x)|(a)/", "a"));
        var original = new DerivedStringable("foo bar"u8);
        var result = Assert.IsType<DerivedStringable>(original.Match("/foo (.*)/"));
        Assert.NotSame(original, result);
        Assert.Equal("bar", result.Value());
        Assert.Equal("foo bar", original.Value());
        var raw = Str.Of(new byte[] { 0xff, 0x61 });
        var parts = raw.MatchAllUtf8("/(.)/");
        parts[0][0] = 0;
        Assert.Equal(new byte[] { 0xff, 0x61 }, raw.ToBytes());
        Assert.Equal("/w==", raw.Match("/(.)/").ToBase64().Value());
        Assert.Equal("", Str.Match("/x/", null));
        Assert.Empty(Str.MatchAll("/x/", null));
    }

    [Fact]
    public void IterablePatternsUseValuesStopAtFirstMatchAndDispose()
    {
        var disposed = false;
        IEnumerable<string> Patterns()
        {
            try { yield return "/foo/"; throw new InvalidOperationException("The first pattern already matched."); }
            finally { disposed = true; }
        }
        Assert.True(Str.IsMatch(Patterns(), "foo"));
        Assert.True(disposed);
        Assert.True(Str.IsMatch(new Collection(new Dictionary<string, string> { ["pattern"] = "/foo/" }), "foo"));
        Assert.False(Str.IsMatch(Array.Empty<string>(), "foo"));
        Assert.True(Str.IsMatch("/^1\\.0E\\+15$/", 1e15));
        Assert.True(Str.IsMatch("/^$/", null));
        var failure = new InvalidOperationException("source failure");
        IEnumerable<string> Fails() { yield return "/missing/"; throw failure; }
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => Str.IsMatch(Fails(), "foo")));
    }

    private sealed class DerivedStringable(ReadOnlySpan<byte> value) : Stringable(value)
    {
        protected override Stringable New(ReadOnlySpan<byte> bytes) => new DerivedStringable(bytes);
    }
}
