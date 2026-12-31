using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Tests.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringSubstringReplacementTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-substring-replacement.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedSubstringReplacement(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        object? Value(string name) => FilePresenceValidationTests.Native(row.GetProperty(name));
        object Run() => Str.SubstrReplace(Value("subject")!, Value("replacement"), Value("offset"), Value("length"));
        if (row.TryGetProperty("error", out var error)) { Assert.Equal("TypeError", error.GetString()); Assert.Throws<ArgumentException>(Run); return; }
        Assert.Equal(JsonSerializer.Serialize(Value("expected")), JsonSerializer.Serialize(Run()));
    }
    [Fact]
    public void TypedOffsetsAndIterableInputsUseUnicodeScalars()
    {
        Assert.Equal("A!Б", Str.SubstrReplace("A😀Б", "!", 1, 1));
        Assert.Equal("abc!", Str.SubstrReplace("abc", "!", int.MaxValue));
        Assert.Equal("!", Str.SubstrReplace("abc", "!", int.MinValue));
        Assert.Equal("ac", Str.SubstrReplace("abc", Array.Empty<string>(), 1, 1));
        Assert.Equal(new[] { "aXc", "" }, Str.SubstrReplace(new Collection(new[] { "abc", "def" }), new[] { "X" }, new[] { 1 }, new[] { 1 }));
        Assert.Throws<ArgumentNullException>(() => Str.SubstrReplace((string)null!, "X"));
    }
}
