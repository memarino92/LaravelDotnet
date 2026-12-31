using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class RuleFactoryTests
{
    private enum ArrayKeys { [JsonStringEnumMemberName("key_1")] key_1, [JsonStringEnumMemberName("key_2")] key_2 }
    private enum ArrayKeysBacked { [JsonStringEnumMemberName("key_1")] key_1, [JsonStringEnumMemberName("key_2")] key_2 }
    private static IEnumerable<object[]> Rows(string section)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "rule-factories.json")));
        var number = 0; foreach (var row in fixture.RootElement.GetProperty(section).EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    public static IEnumerable<object[]> Strings() => Rows("strings");
    public static IEnumerable<object[]> Cases() => Rows("cases");
    public static IEnumerable<object[]> Compilations() => Rows("compilation");

    private static object? Native(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$enum", out var kind))
            return kind.GetString() == "ArrayKeys" ? System.Enum.Parse<ArrayKeys>(value.GetProperty("case").GetString()!) : System.Enum.Parse<ArrayKeysBacked>(value.GetProperty("case").GetString()!);
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$content", out var content))
            return content.GetString() == "contains" ? (object)Rule.Contains(new object?[] { Native(value.GetProperty("values")) }) : Rule.DoesntContain(new object?[] { Native(value.GetProperty("values")) });
        if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Native).ToArray();
        if (value.ValueKind == JsonValueKind.Object && !value.EnumerateObject().Any(property => property.Name.StartsWith('$')))
            return value.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value), StringComparer.Ordinal);
        return FilePresenceValidationTests.Native(value);
    }
    private static bool JsonCompatible(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().All(property => !property.Name.StartsWith('$') && JsonCompatible(property.Value)),
        JsonValueKind.Array => value.EnumerateArray().All(JsonCompatible), _ => true
    };

    [Fact]
    public void ExposesEveryPublicMethodInPinnedLaravelRule()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "rule-factories.json")));
        var expected = fixture.RootElement.GetProperty("factoryMethods").EnumerateArray().Select(value => value.GetString()).Order(StringComparer.Ordinal);
        var actual = typeof(Rule).GetMethods(BindingFlags.Public | BindingFlags.Static).Select(method => char.ToLowerInvariant(method.Name[0]) + method.Name[1..]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        Assert.Empty(expected.Except(actual, StringComparer.Ordinal));
    }

    [Theory, MemberData(nameof(Strings))]
    public void ContentFactoriesMatchEveryOriginalStringAssertion(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        Assert.True(row.GetProperty("expected").GetString() == Native(row.GetProperty("rule"))!.ToString(), $"Content string {number}: {json}");
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task ContentFactoriesMatchOriginalAndMatrixValidation(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var rules = Assert.IsType<Dictionary<string, object?>>(Native(row.GetProperty("rules")));
        var input = Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
        var expected = Native(row.GetProperty("errors"));
        var validator = new FileValidator(rules, options => { foreach (var name in new[] { "contains", "doesnt_contain", "array" }) options.Messages[name] = "validation." + name; });
        var errors = await validator.ValidateAsync(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Content case {number}: {json}");
        NativeValidatedOutputTests.Compare(expected, errors.ToDictionary());
        if (row.TryGetProperty("validated", out var validated)) NativeValidatedOutputTests.Compare(Native(validated), await validator.ValidatedAsync(input));
        if (!JsonCompatible(row.GetProperty("input"))) return;
        var jsonValidator = new JsonValidator(rules, options => { foreach (var name in new[] { "contains", "doesnt_contain", "array" }) options.Messages[name] = "validation." + name; });
        NativeValidatedOutputTests.Compare(expected, (await jsonValidator.ValidateAsync(row.GetProperty("input"))).ToDictionary());
    }

    private static object? Normalize(object? value)
    {
        if (value is IParameterizedValidationRule parameterized) return new Dictionary<string, object?> { ["$parameter"] = parameterized.ToArray().Select(Normalize).ToArray() };
        if (!Arr.Accessible(value)) return value;
        return Arr.IsList(value!) ? Arr.Entries(value!).Select(pair => Normalize(pair.Value)).ToArray()
            : Arr.Entries(value!).ToDictionary(pair => pair.Key, pair => Normalize(pair.Value), StringComparer.Ordinal);
    }

    [Theory, MemberData(nameof(Compilations))]
    public void PublicCompileMatchesPinnedRuleMapsGroupsAndCallbackScopes(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var data = Native(row.GetProperty("data")) as Dictionary<string, object?> ?? [];
        var trace = new List<object?>();
        object? Rules(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object)
            {
                if (value.TryGetProperty("$when", out var condition)) return Rule.When(condition.GetString() == "always" || data.GetValueOrDefault("enabled") is true,
                    Rules(value.GetProperty("rules")), value.TryGetProperty("otherwise", out var otherwise) ? Rules(otherwise) : null);
                if (value.TryGetProperty("$forEach", out var nested)) return Rule.ForEach(context =>
                {
                    trace.Add(new Dictionary<string, object?> { ["value"] = context.Value, ["attribute"] = context.Attribute, ["data"] = context.Data, ["context"] = context.Context });
                    return Rules(nested);
                });
                if (value.TryGetProperty("$acceptedIf", out var accepted)) return Rule.AcceptedIf(accepted[0].GetString()!, Native(accepted[1]));
                return value.EnumerateObject().ToDictionary(property => property.Name, property => Rules(property.Value), StringComparer.Ordinal);
            }
            return value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(Rules).ToArray() : Native(value);
        }
        var compiled = Rule.Compile(row.GetProperty("attribute").GetString()!, Rules(row.GetProperty("definition")), data);
        NativeValidatedOutputTests.Compare(Native(row.GetProperty("rules")), Normalize(compiled.Rules), $"Compile rules {number}");
        NativeValidatedOutputTests.Compare(Native(row.GetProperty("implicitAttributes")), Normalize(compiled.ImplicitAttributes), $"Compile groups {number}");
        var expectedTrace = Assert.IsType<object?[]>(Native(row.GetProperty("trace")));
        foreach (var item in expectedTrace) { var entry = Assert.IsType<Dictionary<string, object?>>(item); entry["attribute"] = Convert.ToString(entry["attribute"], System.Globalization.CultureInfo.InvariantCulture); }
        NativeValidatedOutputTests.Compare(expectedTrace, Normalize(trace), $"Compile callbacks {number}");
    }

    [Fact]
    public void CompileReturnsReadOnlyMapsAndDoesNotMutateInput()
    {
        var data = new Dictionary<string, object?> { ["items.0"] = "one", ["items.1"] = "two" };
        var result = Rule.Compile("items.*", new[] { "distinct", "string" }, data);
        Assert.Equal(new[] { "items.0", "items.1" }, result.Rules.Keys);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, IReadOnlyList<object?>>)result.Rules).Add("other", []));
        Assert.Throws<NotSupportedException>(() => ((IList<object?>)result.Rules["items.0"]).Add("integer"));
        Assert.Equal(new[] { "items.0", "items.1" }, data.Keys);
    }

    [Fact]
    public async Task FactoryAlternativesAcceptScalarArraysAndKeyedFields()
    {
        var alternative = Rule.AnyOf(new object?[] { new object[] { "integer", "min:3" }, new Dictionary<string, object[]> { ["kind"] = [Rule.In("note")], ["text"] = [Rule.Required(), Rule.String().Min(2)] } });
        var validator = new FileValidator(new Dictionary<string, object[]> { ["value"] = [alternative] });
        Assert.Equal(0, (await validator.ValidateAsync(new Dictionary<string, object?> { ["value"] = 3 })).Count);
        Assert.Equal(0, (await validator.ValidateAsync(new Dictionary<string, object?> { ["value"] = new Dictionary<string, object?> { ["kind"] = "note", ["text"] = "hi" } })).Count);
        Assert.Single((await validator.ValidateAsync(new Dictionary<string, object?> { ["value"] = new Dictionary<string, object?> { ["kind"] = "other", ["text"] = "x" } })).All());
    }

    [Fact]
    public async Task UnlessPredicatesReceiveDataAndSelectTheFallbackWithoutMutatingIt()
    {
        var calls = 0;
        var validator = new FileValidator(new Dictionary<string, object?> { ["name"] = Rule.Unless(data => { calls++; Assert.Equal(new[] { "enabled" }, data.Keys); return data["enabled"] is true; }, Rule.Required(), Rule.Nullable()) });
        var input = new Dictionary<string, object?> { ["enabled"] = true };
        Assert.Equal(0, (await validator.ValidateAsync(input)).Count); Assert.True((bool)input["enabled"]!);
        input["enabled"] = false; Assert.Single((await validator.ValidateAsync(input)).All()); Assert.Equal(2, calls);
    }
}
