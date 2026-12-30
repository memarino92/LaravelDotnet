using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class UrlValidationTests
{
    [Fact]
    public void UrlCategoriesMatchPinnedPredicatesForEveryUnicodeScalar()
    {
        using var source = typeof(Str).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UnicodeTextProperties")!;
        using var metadata = JsonDocument.Parse(source);
        using var digest = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        Span<byte> buffer = stackalloc byte[2];
        for (var code = 0; code <= 0x10ffff; code++)
        {
            if (code is >= 0xd800 and <= 0xdfff) continue;
            var flags = UnicodeTextProperties.Flags(code);
            buffer[0] = (byte)(((flags & 16) != 0 ? 1 : 0) | ((flags & 32) != 0 ? 2 : 0) | ((flags & 2) != 0 ? 4 : 0) | ((flags & 64) != 0 ? 8 : 0));
            buffer[1] = (byte)UnicodeTextProperties.AsciiCaseEquivalent(code);
            digest.AppendData(buffer);
        }
        Assert.Equal(metadata.RootElement.GetProperty("urlSha256").GetString(), Convert.ToHexStringLower(digest.GetHashAndReset()));
    }
    [Fact]
    public void SharedHelperAndJsonRulesMatchNativeProtocolAndUnicodeReferences()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-urls.json")));
        var count = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var origin = row.GetProperty("source").GetString()!;
            if (!origin.StartsWith("testValidateUrl", StringComparison.Ordinal) && origin is not ("urlProtocolPatterns" or "urlUnicodePositions")) continue;
            count++;
            var rule = row.GetProperty("rules").EnumerateObject().Single();
            var declaration = rule.Value.GetString()!;
            var colon = declaration.IndexOf(':');
            var protocols = colon < 0 ? [] : JsonValidator.ParseFileParameters(declaration[(colon + 1)..]);
            var value = row.GetProperty("input").GetProperty(rule.Name).GetString()!;
            var expected = row.GetProperty("valid").GetBoolean();
            Assert.Equal(expected, Str.IsUrl(value, protocols));
            var errors = new JsonValidator(new Dictionary<string, string> { [rule.Name] = declaration }).Validate(row.GetProperty("input"));
            Assert.Equal(expected, errors.Count == 0);
        }
        Assert.Equal(317, count);
    }
    public static IEnumerable<object[]> Cases()
    {
        using var source = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "url-validation.json")));
        foreach (var row in source.RootElement.EnumerateArray()) yield return [row[0].GetString()!, row[1].GetBoolean()];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void PinnedLaravelUrlProvidersPassHelperAndValidation(string value, bool expected)
    {
        Assert.Equal(expected, Str.IsUrl(value));
        var input = JsonSerializer.SerializeToElement(new { url = value });
        Assert.Equal(expected, new JsonValidator(new Dictionary<string, string> { ["url"] = "url" }).Validate(input).Count == 0);
    }
    [Theory]
    [InlineData("http://localhost", true)]
    [InlineData("foo://bar", false)]
    [InlineData("http://[::1]/", true)]
    [InlineData("http://[2001:db8::1]:80/path", true)]
    [InlineData("http://[::ffff:192.0.2.1]/", true)]
    [InlineData("http://[::ffff:127.1]/", false)]
    [InlineData("http://[::ffff:999.1.2.3]/", false)]
    [InlineData("http://[fe80::1%25eth0]/", false)]
    [InlineData("http://user:pass@example.com/path?q=a%20b#yes", true)]
    [InlineData("http://user:pass@example.com/bad%xx", false)]
    [InlineData("https://example.com/a b", false)]
    [InlineData("coap+tcp://example.com", true)]
    [InlineData("http://😀.com", true)]
    [InlineData("http://𐐀.com", true)]
    [InlineData("http://example.𐐀", true)]
    [InlineData("http://example.com/𐐀", true)]
    [InlineData("http://example.com/😀", false)]
    [InlineData("http://😀", false)]
    [InlineData("http://a.😀", false)]
    [InlineData("http://[::𝒂]", false)]
    public void AdditionalAddressAndEncodingCases(string value, bool expected) => Assert.Equal(expected, Str.IsUrl(value));
    [Fact]
    public void ProtocolOverridesArePatternsAndCaseInsensitive()
    {
        Assert.True(Str.IsUrl("foo://bar", "https", "foo")); Assert.False(Str.IsUrl("http://laravel.com", "https"));
        Assert.True(Str.IsUrl("FOO://bar", "foo")); Assert.True(Str.IsUrl("foo://bar", "f.*"));
        var validator = new JsonValidator(new Dictionary<string, string> { ["url"] = "url:https,foo" });
        Assert.Equal(0, validator.Validate(JsonSerializer.SerializeToElement(new { url = "foo://bar" })).Count);
        Assert.NotEmpty(validator.Validate(JsonSerializer.SerializeToElement(new { url = "http://laravel.com" })).All());
    }
    [Fact]
    public void NonStringsMissingAndNullableFollowExistingValidationRules()
    {
        Assert.False(Str.IsUrl(null)); Assert.False(Str.IsUrl(42)); Assert.False(Str.IsUrl(new[] { "https://laravel.com" }));
        var validator = new JsonValidator(new Dictionary<string, string> { ["url"] = "nullable|url" });
        Assert.Equal(0, validator.Validate(JsonSerializer.SerializeToElement(new { url = (string?)null })).Count);
        Assert.Equal(0, validator.Validate(JsonSerializer.SerializeToElement(new { other = true })).Count);
        Assert.NotEmpty(validator.Validate(JsonSerializer.SerializeToElement(new { url = 42 })).All());
    }
}
