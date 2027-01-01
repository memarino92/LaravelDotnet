using System.Text;
using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleCommandLineTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        var index = 0; foreach (var row in fixture.RootElement.GetProperty("tokenization").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void NativeStringInputTokensPreserveEveryByte(int index, string reference)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        var actual = ConsoleCommandLine.TokenizeUtf8(Convert.FromBase64String(row.GetProperty("input").GetString()!));
        var expected = row.GetProperty("tokens").EnumerateArray().Select(value => Convert.FromBase64String(value.GetString()!)).ToArray();
        Assert.Equal(expected.Length, actual.Count);
        for (var token = 0; token < expected.Length; token++) Assert.Equal(expected[token], actual[token]);
    }
    [Fact]
    public void StringApiKeepsUnicodeAndRejectsLossyDecodedEscapes()
    {
        Assert.Equal(new[] { "demo", "日本語", "😀 café" }, ConsoleCommandLine.Tokenize("demo 日本語 \"😀 café\""));
        Assert.Throws<DecoderFallbackException>(() => ConsoleCommandLine.Tokenize("demo \"\\377\""));
        Assert.Throws<EncoderFallbackException>(() => ConsoleCommandLine.Tokenize("\uD800"));
        var text = new string('x', 100_000);
        Assert.Equal(new[] { text, "open\"" + text }, ConsoleCommandLine.Tokenize(text + " open\"" + text));
    }
}
