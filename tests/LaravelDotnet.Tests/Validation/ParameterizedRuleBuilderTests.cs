using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ParameterizedRuleBuilderTests
{
    private static IEnumerable<object[]> Rows(string section)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "parameterized-rule-builders.json")));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty(section).EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    public static IEnumerable<object[]> Builders() => Rows("builders");
    public static IEnumerable<object[]> Parses() => Rows("parses");
    public static IEnumerable<object[]> Cases() => Rows("cases");

    private static object? Rule(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (value.TryGetProperty("$forEach", out var nested)) return new ForEachValidationRule(_ => Rule(nested));
            if (value.TryGetProperty("$when", out var selected)) return new ConditionalValidationRules(true, Rule(selected));
            if (value.TryGetProperty("$rule", out var name))
            {
                var properties = value.GetProperty("properties");
                if (name.GetString() == "CurrentPassword")
                {
                    var password = LaravelDotnet.Validation.Rule.CurrentPassword(); var guard = properties.GetProperty("guard");
                    return guard.ValueKind == JsonValueKind.Null ? password : password.Guard(guard.GetString()!);
                }
                if (name.GetString() == "Url")
                {
                    var url = LaravelDotnet.Validation.Rule.Url(); var protocols = properties.GetProperty("protocols");
                    return protocols.ValueKind == JsonValueKind.Null ? url : url.Protocols(protocols.EnumerateArray().Select(item => item.GetString()!).ToArray());
                }
                if (name.GetString() == "Uuid")
                {
                    var uuid = LaravelDotnet.Validation.Rule.Uuid(); var version = properties.GetProperty("version");
                    return version.ValueKind == JsonValueKind.Null ? uuid : version.ValueKind == JsonValueKind.String ? uuid.Version(version.GetString()!) : uuid.Version(version.GetInt64());
                }
                if (name.GetString() == "Timezone") return LaravelDotnet.Validation.Rule.Timezone(FilePresenceValidationTests.Native(properties.GetProperty("arguments")));
                if (name.GetString() == "IpAddress")
                {
                    var ip = LaravelDotnet.Validation.Rule.Ip(); var version = properties.GetProperty("version");
                    return version.ValueKind == JsonValueKind.Null ? ip : ip.Version(version.GetInt32());
                }
                if (name.GetString() == "Regex") return LaravelDotnet.Validation.Rule.Regex(properties.GetProperty("pattern").GetString()!);
                if (name.GetString() == "NotRegex") return LaravelDotnet.Validation.Rule.NotRegex(properties.GetProperty("pattern").GetString()!);
                if (name.GetString() == "Confirmed")
                {
                    var confirmed = new ConfirmedValidationRule();
                    return properties.GetProperty("confirmationField").ValueKind == JsonValueKind.Null ? confirmed : confirmed.CustomField(properties.GetProperty("confirmationField").GetString()!);
                }
                if (name.GetString() == "Distinct")
                {
                    var distinct = new DistinctValidationRule();
                    foreach (var option in properties.GetProperty("options").EnumerateArray())
                        if (option.GetString() == "strict") distinct.Strict(); else distinct.IgnoreCase();
                    return distinct;
                }
                var factory = typeof(LaravelDotnet.Validation.Rule).GetMethod(name.GetString()!)!;
                if (properties.TryGetProperty("values", out var values))
                    return factory.Invoke(null, [properties.GetProperty("anotherField").GetString()!, new object?[] { FilePresenceValidationTests.Native(values) }]);
                if (properties.TryGetProperty("fields", out var fields) || properties.TryGetProperty("keys", out fields))
                    return factory.Invoke(null, [new object?[] { FilePresenceValidationTests.Native(fields) }]);
                return factory.Invoke(null, [properties.EnumerateObject().Single().Value.GetString()!]);
            }
            return value.EnumerateObject().ToDictionary(property => property.Name, property => Rule(property.Value), StringComparer.Ordinal);
        }
        return value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(Rule).ToArray() : FilePresenceValidationTests.Native(value);
    }

    [Theory, MemberData(nameof(Builders))]
    public void PreservesBuilderArraysAndLegacyStrings(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var rule = Rule(row.GetProperty("rule"));
        if (row.TryGetProperty("array", out var array)) NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(array), Assert.IsAssignableFrom<IParameterizedValidationRule>(rule).ToArray().ToArray(), $"Builder {number}");
        Assert.Equal(row.GetProperty("text").GetString(), rule!.ToString());
    }

    [Theory, MemberData(nameof(Parses))]
    public void PreservesParametersWithoutCsvSerialization(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var rule = Assert.IsAssignableFrom<IParameterizedValidationRule>(Rule(row.GetProperty("rule")));
        NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("expected")[1]), rule.ToArray().Skip(1).ToArray(), $"Parse {number}");
    }

    private static readonly string[] MessageNames = ["accepted_if", "declined_if", "missing_if", "missing_unless", "present_if", "present_unless", "in_array_keys", "missing_with", "missing_with_all", "present_with", "present_with_all", "prohibits", "required_array_keys", "required_with", "required_with_all", "required_without", "required_without_all", "distinct", "confirmed", "in_array", "prohibited_if_accepted", "prohibited_if_declined", "required_if_accepted", "required_if_declined", "boolean"];

    [Theory, MemberData(nameof(Cases))]
    public Task MatchesSourceValidationInBothInputPipelines(int number, string json) => Verify(number, json, asynchronous: false);

    [Theory, MemberData(nameof(Cases))]
    public Task MatchesSourceValidationThroughAsyncPipelines(int number, string json) => Verify(number, json, asynchronous: true);

    private static async Task Verify(int number, string json, bool asynchronous)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var rules = Assert.IsType<Dictionary<string, object?>>(Rule(row.GetProperty("rules")));
        var input = FilePresenceValidationTests.Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
        var native = new FileValidator(rules, options => { foreach (var name in MessageNames) options.Messages[name] = "validation." + name; });
        var expected = FilePresenceValidationTests.Native(row.GetProperty("errors"));
        var errors = asynchronous ? await native.ValidateAsync(input) : native.Validate(input);
        Assert.Equal(row.GetProperty("valid").GetBoolean(), errors.Count == 0);
        NativeValidatedOutputTests.Compare(expected, errors.ToDictionary(), $"Native case {number}");
        if (row.TryGetProperty("validated", out var validated))
            NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(validated), (asynchronous ? await native.ValidatedAsync(input) : native.Validated(input)), $"Native output {number}");
        var validator = new JsonValidator(rules, options => { foreach (var name in MessageNames) options.Messages[name] = "validation." + name; });
        NativeValidatedOutputTests.Compare(expected, (asynchronous ? await validator.ValidateAsync(row.GetProperty("input")) : validator.Validate(row.GetProperty("input"))).ToDictionary(), $"JSON case {number}");
    }

    [Fact]
    public void CapturesMutableBuilderAndParameterArraysAtConstruction()
    {
        object?[] fields = ["peer"];
        var required = new RequiredWithValidationRule(fields); fields[0] = "different";
        var confirmation = new ConfirmedValidationRule().CustomField("peer");
        var validator = new FileValidator(new Dictionary<string, object[]> { ["field"] = [required, confirmation] });
        confirmation.CustomField("different");
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["field"] = "same", ["peer"] = "same" }).Count);
        Assert.NotEmpty(validator.Validate(new Dictionary<string, object?> { ["peer"] = "same" }).All());
    }

    private sealed class DirectParameters : IParameterizedValidationRule
    {
        public IReadOnlyList<object?> ToArray() => ["accepted_if", "peer", "foo\\\",admin,true"];
        public override string ToString() => throw new InvalidOperationException("Legacy serialization must not run.");
    }

    [Fact]
    public void ApplicationRulesCanSupplyParametersWithoutImplementingLegacySerialization()
    {
        var validator = new FileValidator(new Dictionary<string, object[]> { ["terms"] = [new DirectParameters()] });
        Assert.NotEmpty(validator.Validate(new Dictionary<string, object?> { ["peer"] = "foo\\\",admin,true", ["terms"] = false }).All());
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["peer"] = "different", ["terms"] = false }).Count);
    }
}
