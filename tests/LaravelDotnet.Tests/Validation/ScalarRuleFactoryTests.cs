using System.Reflection;
using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ScalarRuleFactoryTests
{
    private static IEnumerable<object[]> Rows(string section)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "scalar-rule-factories.json")));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty(section).EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    public static IEnumerable<object[]> Factories() => Rows("factories");
    public static IEnumerable<object[]> Builders() => Rows("builders");
    public static IEnumerable<object[]> BuilderErrors() => Rows("builderErrors");
    public static IEnumerable<object[]> Cases() => Rows("cases");

    private static object Builder(JsonElement descriptor)
    {
        var arguments = descriptor.GetProperty("arguments").EnumerateArray().ToArray();
        object builder = descriptor.GetProperty("$scalarFactory").GetString() switch
        {
            "ip" => Rule.Ip(), "uuid" => Rule.Uuid(), "url" => Rule.Url(),
            "timezone" => arguments.Length == 0 ? Rule.Timezone() : Rule.Timezone(FilePresenceValidationTests.Native(arguments[0])),
            "regex" => Rule.Regex(arguments[0].GetString()!), "notRegex" => Rule.NotRegex(arguments[0].GetString()!),
            _ => throw new InvalidOperationException("Unknown scalar factory.")
        };
        foreach (var call in descriptor.GetProperty("calls").EnumerateArray())
        {
            var values = call[1].EnumerateArray().ToArray();
            if (builder is IpAddressValidationRule ip) ip.Version(values[0].GetInt32());
            else if (builder is UuidValidationRule uuid)
            { if (values[0].ValueKind == JsonValueKind.String) uuid.Version(values[0].GetString()!); else uuid.Version(values[0].GetInt32()); }
            else if (builder is UrlValidationRule url) url.Protocols(values[0].EnumerateArray().Select(value => value.GetString()!).ToArray());
            else throw new InvalidOperationException("Unexpected fluent call.");
        }
        return builder;
    }

    private static object? Schema(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (value.TryGetProperty("$scalarFactory", out _)) return Builder(value);
            if (value.TryGetProperty("$when", out var selected)) return new ConditionalValidationRules(true, Schema(selected));
            if (value.TryGetProperty("$forEach", out var nested)) return new ForEachValidationRule(_ => Schema(nested));
            return value.EnumerateObject().ToDictionary(property => property.Name, property => Schema(property.Value), StringComparer.Ordinal);
        }
        return value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(Schema).ToArray() : FilePresenceValidationTests.Native(value);
    }

    [Theory, MemberData(nameof(Factories))]
    public void SimpleFactoriesMatchOriginalAssertions(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var name = row.GetProperty("method").GetString()!; name = char.ToUpperInvariant(name[0]) + name[1..];
        var method = typeof(Rule).GetMethod(name, BindingFlags.Public | BindingFlags.Static)!;
        var arguments = row.GetProperty("arguments").EnumerateArray().Select(FilePresenceValidationTests.Native).ToArray();
        if (arguments.Length == 0 && method.GetParameters().Length > 0) arguments = [Type.Missing];
        Assert.True(Equals(row.GetProperty("expected").GetString(), method.Invoke(null, arguments)), $"Factory {number}: {json}");
    }

    [Theory, MemberData(nameof(Builders))]
    public void BuildersMatchSourceStringsAndParameterArrays(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var builder = Builder(row.GetProperty("rule"));
        Assert.Equal(row.GetProperty("text").GetString(), builder.ToString());
        if (row.TryGetProperty("array", out var array))
            NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(array), Assert.IsAssignableFrom<IParameterizedValidationRule>(builder).ToArray().ToArray(), $"Builder {number}");
    }

    [Theory, MemberData(nameof(BuilderErrors))]
    public void InvalidIpVersionsRetainSourceDiagnostics(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var error = Assert.Throws<ArgumentException>(() => Builder(row.GetProperty("rule")));
        Assert.True(row.GetProperty("message").GetString() == error.Message, $"Builder error {number}: {error.Message}");
    }

    private static readonly string[] MessageNames = ["ip", "ipv4", "ipv6", "uuid", "url", "timezone", "regex", "not_regex", "boolean", "accepted_if"];

    [Theory, MemberData(nameof(Cases))]
    public void ValidationAndOutputMatchSourceThroughBothPipelines(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var rules = Assert.IsType<Dictionary<string, object?>>(Schema(row.GetProperty("rules")));
        var input = FilePresenceValidationTests.Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
        var native = new FileValidator(rules, options => { foreach (var name in MessageNames) options.Messages[name] = "validation." + name; });
        var expected = FilePresenceValidationTests.Native(row.GetProperty("errors"));
        var errors = native.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Case {number}: {json}");
        NativeValidatedOutputTests.Compare(expected, errors.ToDictionary(), $"Native errors {number}");
        if (row.TryGetProperty("validated", out var validated))
            NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(validated), native.Validated(input), $"Output {number}");
        var validator = new JsonValidator(rules, options => { foreach (var name in MessageNames) options.Messages[name] = "validation." + name; });
        NativeValidatedOutputTests.Compare(expected, validator.Validate(row.GetProperty("input")).ToDictionary(), $"JSON errors {number}");
    }

    [Fact]
    public void ParameterizedFactoriesSnapshotListsAndFluentState()
    {
        var protocols = new[] { "https" }; var url = Rule.Url().Protocols(protocols); protocols[0] = "http";
        var uuid = Rule.Uuid().Version(4);
        var validator = new FileValidator(new Dictionary<string, object[]> { ["link"] = [url], ["id"] = [uuid] });
        url.Protocols("http"); uuid.Version(7);
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["link"] = "https://example.com", ["id"] = "550e8400-e29b-41d4-a716-446655440000" }).Count);
    }

    [Fact]
    public void NullConditionalValuesAreSingleParametersAndNullTimezoneSelectsDefaults()
    {
        IParameterizedValidationRule[] rules = [Rule.AcceptedIf("peer", null), Rule.DeclinedIf("peer", null), Rule.MissingIf("peer", null), Rule.MissingUnless("peer", null), Rule.PresentIf("peer", null), Rule.PresentUnless("peer", null)];
        foreach (var rule in rules) Assert.Equal(new object?[] { "peer", "null" }, rule.ToArray().Skip(1));
        Assert.Equal(new object?[] { "accepted_if", "peer", "null" }, new AcceptedIfValidationRule("peer", null).ToArray());
        Assert.Equal(new object?[] { "timezone" }, Rule.Timezone(null).ToArray());
    }
}
