using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeEmailValidationTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        foreach (var fixture in new[] { "email-validation.json", "email-spoof-validation.json" })
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture)));
            var number = 0;
            foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [fixture, ++number, row.GetRawText()];
        }
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesPinnedSyntaxAndSpoofCases(string fixture, int number, string json)
    {
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement;
        var rules = JsonSerializer.Deserialize<Dictionary<string, string>>(row.GetProperty("rules"))!;
        var input = row.GetProperty("input").EnumerateObject().ToDictionary(property => property.Name, property => (object?)property.Value.Clone());
        if (row.TryGetProperty("nativeStringable", out var stringable) && stringable.GetBoolean()) input["x"] = new EmailText(row.GetProperty("input").GetProperty("x").GetString()!);
        var validator = new FileValidator(rules, options => options.EmailValidators[@"Egulias\EmailValidator\Validation\NoRFCWarningsValidation"] = value => new EmailValidationRule().Strict().Passes(value));
        Assert.True((validator.Validate(input).Count == 0) == row.GetProperty("valid").GetBoolean(), $"Native email {fixture} case {number}");
    }

    [Fact]
    public void NativeEmailSnapshotsStrategiesAndPreservesNativeCallbackValues()
    {
        FileValidationOptions? configuration = null;
        var seen = new List<string>();
        var original = new EmailText("original input");
        var callbackRan = false;
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "email:company,company|inspect" }, options =>
        {
            configuration = options;
            options.EmailValidators["company"] = value => { seen.Add(value); return true; };
            options.CustomRules["inspect"] = new JsonValidationRule(context => callbackRan = ReferenceEquals(original, context.NativeValue));
        });
        configuration!.EmailValidators["company"] = _ => false;
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["x"] = original }).Count);
        Assert.True(callbackRan);
        Assert.Equal(new[] { "original input" }, seen);
        foreach (var value in new object[] { 1, true, new object(), new[] { "a@example.com" }, "x\r@example.com", new string('x', 255) })
            Assert.Equal(1, validator.Validate(new Dictionary<string, object?> { ["x"] = value }).Count);
        Assert.Single(seen);
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, string> { ["x"] = "email" }, options => options.EmailValidators[""] = _ => true));
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, string> { ["x"] = "email" }, options => options.EmailValidators["null"] = null!));
    }

    [Fact]
    public void NativeDnsSnapshotsResolverAndUsesCanonicalWildcardMessages()
    {
        FileValidationOptions? configuration = null;
        var hosts = new List<(string Host, EmailDnsQuery Query)>();
        using var stream = new MemoryStream("upload"u8.ToArray());
        var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, stream.Length, "copy", "copy.txt");
        var validator = new FileValidator(new Dictionary<string, string> { ["contacts.*"] = "nullable|email:rfc,dns", ["copy"] = "file" }, options =>
        {
            configuration = options;
            options.EmailDnsResolver = (host, query) => { hosts.Add((host, query)); return new([new("MX", "mail.example.net")]); };
            options.Attributes["contacts.*"] = "contact";
            options.Messages["email"] = "Invalid :attribute.";
        });
        configuration!.EmailDnsResolver = (_, _) => new([]);
        for (var run = 0; run < 2; run++)
        {
            var errors = validator.Validate(new Dictionary<string, object?> { ["contacts"] = new object?[] { new EmailText("person@example.net"), "bad", null, "" }, ["copy"] = file });
            Assert.Equal(1, errors.Count);
            Assert.Equal("Invalid contact.", errors.First("contacts.1"));
        }
        Assert.Equal(new[] { ("example.net", EmailDnsQuery.AddressAndMailExchange), ("example.net", EmailDnsQuery.IPv6Address), ("example.net", EmailDnsQuery.AddressAndMailExchange), ("example.net", EmailDnsQuery.IPv6Address) }, hosts);
        Assert.Equal(0, stream.Position);
        Assert.Throws<InvalidOperationException>(() => new FileValidator(new Dictionary<string, string> { ["x"] = "email:dns" }));
    }

    private sealed class EmailText(string text)
    {
        public override string ToString() => text;
    }
}
