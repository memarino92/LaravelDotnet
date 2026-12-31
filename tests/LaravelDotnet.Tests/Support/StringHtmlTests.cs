using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Html;
using Xunit;
using HtmlString = LaravelDotnet.Support.HtmlString;

namespace LaravelDotnet.Tests.Support;

public sealed class StringHtmlTests
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    public static IEnumerable<object[]> ValueCases()
    {
        using var fixture = ReadFixture();
        foreach (var original in fixture.RootElement.GetProperty("originals").EnumerateArray())
            foreach (var row in original.GetProperty("events").EnumerateArray()) yield return [original.GetProperty("method").GetString()!, row.GetRawText()];
        foreach (var row in fixture.RootElement.GetProperty("values").EnumerateArray()) yield return ["valueMatrix", row.GetRawText()];
    }
    public static IEnumerable<object[]> StripCases()
    {
        using var fixture = ReadFixture();
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("stripCases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static JsonDocument ReadFixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-html.json")));

    [Theory]
    [MemberData(nameof(ValueCases))]
    public void HtmlValuesReplayOriginalMethods(string source, string json)
    {
        Assert.NotEmpty(source);
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var input = row.GetProperty("input");
        var value = new HtmlString(input.ValueKind == JsonValueKind.Null ? null : Utf8.GetString(Convert.FromBase64String(input.GetString()!)));
        object? actual = row.GetProperty("operation").GetString() switch
        {
            "toHtml" => value.ToHtml(), "toString" => value.ToString(), "isEmpty" => value.IsEmpty(), _ => value.IsNotEmpty()
        };
        var expected = row.GetProperty("result");
        if (expected.ValueKind == JsonValueKind.Null) Assert.Null(actual);
        else if (expected.ValueKind == JsonValueKind.Object) Assert.Equal(Utf8.GetString(Convert.FromBase64String(expected.GetProperty("raw").GetString()!)), actual);
        else Assert.Equal(expected.GetBoolean(), actual);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        ((IHtmlContent)value).WriteTo(writer, HtmlEncoder.Default);
        Assert.Equal(value.ToString(), writer.ToString());
    }

    [Theory]
    [MemberData(nameof(StripCases))]
    public void TagRemovalPreservesPinnedBytesAndAllowedTags(int index, string json)
    {
        Assert.True(index >= 0);
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var bytes = Convert.FromBase64String(row.GetProperty("raw").GetString()!);
        object? allowed = null;
        var declaration = row.GetProperty("allowed");
        if (declaration.ValueKind != JsonValueKind.Null)
        {
            var values = declaration.GetProperty("values").EnumerateArray().Select(value => Convert.FromBase64String(value.GetString()!)).ToArray();
            allowed = declaration.GetProperty("array").GetBoolean() ? values.Cast<object?>().ToArray() : values.Single();
        }
        var original = new Stringable(bytes.AsSpan());
        var result = original.StripTags(allowed);
        Assert.NotSame(original, result);
        var expected = Convert.FromBase64String(row.GetProperty("result").GetString()!);
        Assert.Equal(expected, result.ToBytes());
        Assert.Equal(bytes, original.ToBytes());
        string expectedText;
        try { expectedText = Utf8.GetString(expected); }
        catch (DecoderFallbackException) { Assert.Throws<DecoderFallbackException>(() => result.Value()); return; }
        Assert.Equal(expectedText, result.Value());
    }

    [Fact]
    public void HtmlRenderingAndFluentFactoriesIntegrateWithAspNetCore()
    {
        var value = Str.Of("<b>x&y</b>").ToHtmlString();
        Assert.IsAssignableFrom<IHtmlable>(value);
        Assert.False(value.IsEmpty());
        var builder = new HtmlContentBuilder().Append("<tag>").AppendHtml(value);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        builder.WriteTo(writer, HtmlEncoder.Default);
        Assert.Equal("&lt;tag&gt;<b>x&y</b>", writer.ToString());
        var original = new DerivedStringable("<b>a</b><i>b</i>"u8);
        var stripped = Assert.IsType<DerivedStringable>(original.StripTags(new Collection(new[] { "b" })));
        Assert.Equal("<b>a</b>b", stripped.Value());
        Assert.Equal("<b>a</b><i>b</i>", original.Value());
        Assert.Throws<DecoderFallbackException>(() => new Stringable(new byte[] { 0xff }.AsSpan()).ToHtmlString());
        var derived = new CustomHtmlString();
        Assert.False(derived.IsEmpty());
        using var derivedWriter = new StringWriter(CultureInfo.InvariantCulture);
        derived.WriteTo(derivedWriter, HtmlEncoder.Default);
        Assert.Equal("<i>override</i>", derivedWriter.ToString());
        Assert.Equal(derived.ToString(), derivedWriter.ToString());
    }
    private sealed class DerivedStringable(ReadOnlySpan<byte> value) : Stringable(value)
    {
        protected override Stringable New(ReadOnlySpan<byte> bytes) => new DerivedStringable(bytes);
    }
    private sealed class CustomHtmlString : HtmlString
    {
        public CustomHtmlString() => Html = "stored content";
        public override string ToHtml() => "<i>override</i>";
    }
}
