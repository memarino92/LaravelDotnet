using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Tests.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringReplacementTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-replacement.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedReplacement(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var caseSensitive = row.GetProperty("caseSensitive").GetBoolean();
        if (row.GetProperty("binary").GetBoolean())
        {
            byte[] Bytes(string name) => Convert.FromBase64String(row.GetProperty(name).GetString()!);
            Assert.Equal(Bytes("expected"), Str.ReplaceUtf8(Bytes("search"), Bytes("replacement"), Bytes("subject"), caseSensitive));
            return;
        }
        var search = FilePresenceValidationTests.Native(row.GetProperty("search"));
        var replacement = FilePresenceValidationTests.Native(row.GetProperty("replacement"));
        var subject = FilePresenceValidationTests.Native(row.GetProperty("subject"));
        object Run() => row.GetProperty("method").GetString() == "remove" ? Str.Remove(search, subject, caseSensitive) : Str.Replace(search, replacement, subject, caseSensitive);
        if (row.TryGetProperty("error", out var error)) { Assert.Equal("TypeError", error.GetString()); Assert.Throws<ArgumentException>(Run); return; }
        Assert.Equal(JsonSerializer.Serialize(FilePresenceValidationTests.Native(row.GetProperty("expected"))), JsonSerializer.Serialize(Run()));
    }

    [Fact]
    public void TraversablesAreMaterializedOnceAndSequentialTermsUseEarlierResults()
    {
        var visits = new int[3];
        IEnumerable<string> Source(int index, params string[] values) { visits[index]++; foreach (var value in values) yield return value; }
        Assert.Equal(new[] { "c", "c" }, Str.Replace(Source(0, "a", "b"), Source(1, "b", "c"), Source(2, "a", "b")));
        Assert.Equal(new[] { 1, 1, 1 }, visits);
        Assert.Equal("ſ X", Str.Replace("s", "X", "ſ S", caseSensitive: false));
        Assert.Equal("X X", Str.Replace("žs", "X", "Žſ žS", caseSensitive: false));
        Assert.Equal("", Str.Replace("", "x", ""));
        Assert.Equal("value", Str.Remove(Array.Empty<string>(), "value"));
        Assert.Equal(Encoding.UTF8.GetBytes("X X"), Str.ReplaceUtf8("ž"u8, "X"u8, "Ž ž"u8, caseSensitive: false));
        Assert.Equal(new[] { "b" }, Str.Replace(new Collection(new[] { "a" }), new Collection(new[] { "b" }), new Collection(new[] { "a" })));
        Assert.Equal(new[] { "Fbar", "Bar" }, Str.Remove(new Collection(new[] { "o" }), new Collection(new[] { "Foobar", "Boar" })));
        Assert.Equal(new[] { "Ž", "\ud800" }, Str.Replace("ž", "X", new[] { "Ž", "\ud800" }, caseSensitive: false));
    }
}
