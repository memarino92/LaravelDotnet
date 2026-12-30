using System.Net;
using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ActiveUrlValidationTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "active-url-validation.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesPinnedFakeDnsCasesAndHostMatrix(int number, string json)
    {
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement;
        var queries = new List<string>();
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "active_url" }, options => options.ActiveUrlResolver = host =>
        {
            queries.Add(host);
            return FakeDns(host);
        });
        Assert.True((validator.Validate(row.GetProperty("input")).Count == 0) == row.GetProperty("valid").GetBoolean(), $"Active URL reference case {number}: {row.GetProperty("input")}");
        Assert.Equal(row.GetProperty("queries").EnumerateArray().Select(query => query.GetString()), queries);
    }

    private static bool FakeDns(string host)
    {
        host = host.TrimEnd('.');
        if (host.Length > 253 || IPAddress.TryParse(host, out _)) return false;
        return host.Split('.').All(label => label.Length is > 0 and <= 63 && char.IsAsciiLetterOrDigit(label[0]) && char.IsAsciiLetterOrDigit(label[^1]) && label.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'));
    }

    [Fact]
    public void ResolverFailuresAndExceptionsFailWithCanonicalMessages()
    {
        var policy = new ActiveUrlValidationRule(_ => throw new InvalidOperationException("offline"));
        Assert.False(policy.Passes("http://example.com"));
        Assert.Throws<ArgumentNullException>(() => new ActiveUrlValidationRule(null!));
        foreach (var fluent in new[] { false, true })
        {
            var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = fluent ? "lookup" : "active_url" }, options =>
            {
                options.ActiveUrlResolver = _ => false;
                options.CustomRules["lookup"] = policy.ToJsonRule();
                options.Attributes["x"] = "website";
                options.Messages["active_url"] = "Unreachable :attribute.";
            });
            using var input = JsonDocument.Parse("{\"x\":\"http://example.com\"}");
            Assert.Equal("Unreachable website.", validator.Validate(input.RootElement).First("x"));
        }
    }

    [Fact]
    public void ResolverIsSnapshottedAndOnlyInvokedForParsedHosts()
    {
        JsonValidationOptions? configuration = null;
        var hosts = new List<string>();
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "nullable|active_url" }, options =>
        {
            configuration = options;
            options.ActiveUrlResolver = host => { hosts.Add(host); return true; };
        });
        configuration!.ActiveUrlResolver = _ => false;
        using var input = JsonDocument.Parse("{\"x\":\"//Example.COM/path\"}");
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
        Assert.Equal(new[] { "Example.COM." }, hosts);
        foreach (var json in new[] { "{}", "{\"x\":null}", "{\"x\":\"\"}" })
        {
            using var optional = JsonDocument.Parse(json);
            Assert.Equal(0, validator.Validate(optional.RootElement).Count);
        }
        var missing = new JsonValidator(new Dictionary<string, string> { ["x"] = "active_url" });
        Assert.Throws<InvalidOperationException>(() => missing.Validate(input.RootElement));
        using var malformed = JsonDocument.Parse("{\"x\":\"no-host\"}");
        Assert.Equal(1, missing.Validate(malformed.RootElement).Count);
        Assert.Single(hosts);
    }
}
