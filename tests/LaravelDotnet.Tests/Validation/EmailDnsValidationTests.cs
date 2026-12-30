using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class EmailDnsValidationTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "email-dns-validation.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesPinnedDnsProvidersAndOfflineResponseMatrix(int number, string json)
    {
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement;
        var queries = new List<string[]>();
        EmailDnsResponse Resolve(string host, EmailDnsQuery query)
        {
            var key = query == EmailDnsQuery.IPv6Address ? "ipv6" : "primary";
            queries.Add([host, key]);
            var response = row.TryGetProperty("overrides", out var overrides) && overrides.TryGetProperty(host, out var specific) ? specific.GetProperty(key) : row.GetProperty(key);
            return new(response.GetProperty("records").EnumerateArray().Select(record => new EmailDnsRecord(
                record.ValueKind == JsonValueKind.Object && record.TryGetProperty("type", out var type) ? type.GetString() : null,
                record.ValueKind == JsonValueKind.Object && record.TryGetProperty("target", out var target) ? target.GetString() : null)).ToArray(),
                response.TryGetProperty("error", out var error) && error.GetBoolean());
        }
        var email = row.GetProperty("email").GetString()!;
        Assert.True(new EmailValidationRule().ValidateMxRecord(Resolve).Passes(email) == row.GetProperty("valid").GetBoolean(), $"DNS reference case {number}: {email}");
        Assert.Equal(row.GetProperty("queries").EnumerateArray().Select(query => query[0].GetString() + "/" + query[1].GetString()), queries.Select(query => query[0] + "/" + query[1]));
        queries.Clear();
        var native = new FileValidator(new Dictionary<string, string> { ["x"] = "email:dns" }, options => options.EmailDnsResolver = Resolve);
        Assert.Equal(row.GetProperty("valid").GetBoolean(), native.Validate(new Dictionary<string, object?> { ["x"] = email }).Count == 0);
        Assert.Equal(row.GetProperty("queries").EnumerateArray().Select(query => query[0].GetString() + "/" + query[1].GetString()), queries.Select(query => query[0] + "/" + query[1]));
    }

    [Fact]
    public void SyntaxIsIndependentAndPoliciesSnapshotResolvers()
    {
        var calls = 0;
        EmailDnsResponse Resolve(string host, EmailDnsQuery query)
        {
            calls++;
            return new(query == EmailDnsQuery.AddressAndMailExchange ? [new("MX", "mail.example.net")] : []);
        }
        var policy = new EmailValidationRule().ValidateMxRecord(Resolve);
        var snapshot = policy.ToJsonRule();
        policy.ValidateMxRecord((_, _) => new([]));
        Assert.Equal("email:dns", policy.ToString());
        Assert.False(policy.Passes("user@example.net"));
        JsonValidationOptions? configuration = null;
        var dns = new JsonValidator(new Dictionary<string, string> { ["x"] = "email:dns,dns" }, options =>
        {
            configuration = options;
            options.EmailDnsResolver = Resolve;
        });
        configuration!.EmailDnsResolver = (_, _) => new([]);
        using var input = JsonDocument.Parse("{\"x\":\"not an email@example.net\"}");
        Assert.Equal(0, dns.Validate(input.RootElement).Count);
        var custom = new JsonValidator(new Dictionary<string, string> { ["x"] = "syntax" }, options => options.CustomRules["syntax"] = snapshot);
        Assert.Equal(0, custom.Validate(input.RootElement).Count);
        Assert.Equal(4, calls);
        var rfc = new JsonValidator(new Dictionary<string, string> { ["x"] = "email:rfc,dns" }, options => options.EmailDnsResolver = Resolve);
        var before = calls;
        Assert.Equal("The x field must be a valid email address.", rfc.Validate(input.RootElement).First("x"));
        Assert.Equal(before, calls);
        Assert.Throws<ArgumentNullException>(() => policy.ValidateMxRecord(null!));
    }

    [Fact]
    public void CommonGuardsAndReservedDomainsAvoidResolution()
    {
        var calls = 0;
        var policy = new EmailValidationRule().ValidateMxRecord((_, _) => { calls++; return new([]); });
        Assert.False(policy.Passes("x@example.local"));
        Assert.False(policy.Passes("x@localhost"));
        Assert.False(policy.Passes("x\n@example.net"));
        Assert.False(policy.Passes(new string('x', 255) + "@example.net"));
        Assert.Equal(0, calls);
    }
}
