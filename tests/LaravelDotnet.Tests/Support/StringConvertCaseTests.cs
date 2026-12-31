using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringConvertCaseTests
{
    private static JsonDocument OpenFixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-convert-case.json")));
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = OpenFixture();
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    private static Encoding ReferenceEncoding(int codePage)
    {
        var source = CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.GetEncoding(codePage);
        var encoding = (Encoding)source.Clone();
        encoding.EncoderFallback = new EncoderReplacementFallback("?");
        encoding.DecoderFallback = new DecoderReplacementFallback("?");
        return encoding;
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedCaseConversions(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var input = Convert.FromBase64String(row.GetProperty("input").GetString()!);
        var mode = (StringCaseMode)row.GetProperty("mode").GetInt32();
        var codePage = row.GetProperty("codePage").GetInt32();
        byte[] Run() => codePage == 65001 ? Str.ConvertCase(input, mode) : Str.ConvertCase(input, mode, ReferenceEncoding(codePage));
        if (row.TryGetProperty("error", out var error)) { Assert.Equal("ValueError", error.GetString()); Assert.Throws<ArgumentOutOfRangeException>(Run); return; }
        var expected = Convert.FromBase64String(row.GetProperty("expected").GetString()!);
        Assert.Equal(expected, Run());
        if (row.GetProperty("unicode").GetString() is { } text)
            Assert.Equal(Encoding.UTF8.GetString(expected), Str.ConvertCase(text, mode));
    }
    [Fact]
    public void ModeValuesAndDefaultFoldingMatchThePinnedApi()
    {
        using var fixture = OpenFixture();
        foreach (var mode in fixture.RootElement.GetProperty("modes").EnumerateObject())
            Assert.Equal(mode.Value.GetInt32(), (int)Enum.Parse<StringCaseMode>(mode.Name));
        Assert.Equal("strasse", Str.ConvertCase("Straße"));
        Assert.Equal("STRASSE", Str.ConvertCase("Straße", StringCaseMode.Upper));
        Assert.Equal("STRAßE", Str.ConvertCase("Straße", StringCaseMode.UpperSimple));
        Assert.Throws<ArgumentNullException>(() => Str.ConvertCase((string)null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => Str.ConvertCase("", (StringCaseMode)(-1)));
        var latin5 = ReferenceEncoding(28599);
        Assert.Equal(new byte[] { 0xdd }, Str.ConvertCase(new byte[] { 0x69 }, StringCaseMode.Upper, latin5));
        var strict = new UTF8Encoding(false, true);
        Assert.Throws<DecoderFallbackException>(() => Str.ConvertCase(new byte[] { 0xff }, encoding: strict));
        var custom = (Encoding)Encoding.Latin1.Clone();
        custom.EncoderFallback = new EncoderReplacementFallback("!");
        Assert.Equal(new byte[] { 0x21 }, Str.ConvertCase(new byte[] { 0xb5 }, StringCaseMode.Upper, custom));
    }
}
