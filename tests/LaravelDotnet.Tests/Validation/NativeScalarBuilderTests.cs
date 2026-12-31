using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeScalarBuilderTests
{
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-scalar-builders.json")));

    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = Fixture(); var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText(), fixture.RootElement.GetProperty("now").GetString()!];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedScalarBuilderValidation(int number, string json, string now)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        object[] Declaration(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
            JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : Builder(item)).ToArray(),
            _ => [Builder(value)]
        };
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value));
        var input = FilePresenceValidationTests.Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
        var validator = new FileValidator(rules, options =>
        {
            options.Clock = new FixtureClock(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture));
            foreach (var name in new[] { "numeric", "string", "integer", "decimal", "digits", "digits_between", "min_digits", "max_digits", "multiple_of", "same", "different", "alpha", "alpha_num", "alpha_dash", "ascii", "uppercase", "lowercase", "starts_with", "ends_with", "doesnt_start_with", "doesnt_end_with", "date", "date_format", "date_equals", "after", "before", "after_or_equal", "before_or_equal" }) options.Messages[name] = "validation." + name;
            foreach (var name in new[] { "min", "max", "between", "size", "gt", "gte", "lt", "lte" })
                foreach (var type in new[] { "numeric", "string", "array", "file" }) options.Messages[name + "." + type] = "validation." + name + "." + type;
        });
        var errors = validator.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Scalar builder case {number}: {json}");
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
        NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errorMap")), errors.ToDictionary());
    }

    [Fact]
    public void MatchesEveryPinnedBuilderStringObservation()
    {
        using var fixture = Fixture();
        foreach (var row in fixture.RootElement.GetProperty("strings").EnumerateArray()) Assert.Equal(row.GetProperty("expected").GetString(), Builder(row.GetProperty("rule")).ToString());
    }

    // Replay recorded public fluent calls, including overloads, rather than rebuilding from the expected declaration.
    private static object Builder(JsonElement descriptor)
    {
        var arguments = descriptor.GetProperty("arguments").EnumerateArray().ToArray();
        object builder = descriptor.GetProperty("$builder").GetString() switch
        {
            "numeric" => new NumericValidationRule(arguments[0].GetBoolean()),
            "string" => new StringValidationRule(),
            "date" => new DateValidationRule(arguments[0].ValueKind == JsonValueKind.Null ? null : arguments[0].GetString()),
            _ => throw new InvalidOperationException("Unknown scalar builder.")
        };
        foreach (var call in descriptor.GetProperty("calls").EnumerateArray())
        {
            var name = call[0].GetString()!;
            name = name == "equals" ? "EqualTo" : char.ToUpperInvariant(name[0]) + name[1..];
            var values = call[1].EnumerateArray().Select(value => FilePresenceValidationTests.Native(value)).ToArray();
            var invoked = false;
            foreach (var candidate in builder.GetType().GetMethods().Where(method => method.Name == name))
            {
                var method = candidate.IsGenericMethodDefinition ? candidate.MakeGenericMethod(values.Select(value => value!.GetType()).ToArray()) : candidate;
                var parameters = method.GetParameters();
                if (parameters is [{ ParameterType: var parameterType }] && parameterType == typeof(string[]))
                {
                    method.Invoke(builder, [values.Cast<string>().ToArray()]); invoked = true; break;
                }
                if (values.Length > parameters.Length || parameters.Skip(values.Length).Any(parameter => !parameter.IsOptional)) continue;
                var bound = new object?[parameters.Length]; var compatible = true;
                for (var index = 0; index < parameters.Length; index++)
                {
                    if (index >= values.Length) { bound[index] = parameters[index].DefaultValue; continue; }
                    var value = values[index]; var target = Nullable.GetUnderlyingType(parameters[index].ParameterType) ?? parameters[index].ParameterType;
                    if (target == typeof(int) && value is long integer) bound[index] = checked((int)integer);
                    else if (value is null || target.IsInstanceOfType(value)) bound[index] = value;
                    else { compatible = false; break; }
                }
                if (!compatible) continue;
                method.Invoke(builder, bound); invoked = true; break;
            }
            Assert.True(invoked, $"Unsupported scalar builder call {name}: {call}");
        }
        return builder;
    }

    [Fact]
    public void SnapshotsBuildersAndTheirMetadataAtValidatorConstruction()
    {
        var number = new NumericValidationRule().Max(10);
        var text = new StringValidationRule().Min(2);
        var date = new DateValidationRule("d/m/Y").After("start");
        var validator = new FileValidator(new Dictionary<string, object[]>
        { ["number"] = [number], ["text"] = [text], ["date"] = [date] });
        number.Max(1); text.Min(10); date.Before("01/01/2020");
        var input = new Dictionary<string, object?> { ["number"] = "9", ["text"] = "ok", ["date"] = "15/01/2024", ["start"] = "01/01/2024" };
        Assert.Equal(0, validator.Validate(input).Count);
        input["number"] = "11"; Assert.Single(validator.Validate(input).Get("number"));
        input["number"] = "9"; input["date"] = "01/01/2024"; Assert.Single(validator.Validate(input).Get("date"));
    }

    [Fact]
    public void FluentFilePoliciesAcceptScalarBundlesAndKeepOriginalUploads()
    {
        using var stream = new MemoryStream([1, 2, 3]);
        var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, 3, "photo", "photo.txt");
        var rule = new FileValidationRule().Rules(new StringValidationRule());
        Assert.Equal("file|string", rule.ToString()); Assert.False(rule.Passes(file));
        var validator = new FileValidator(new Dictionary<string, object[]> { ["value"] = [new StringValidationRule().StartsWith("foo|nullable")], ["photo"] = ["file"] });
        var input = new Dictionary<string, object?> { ["value"] = null, ["photo"] = file };
        Assert.Same(file, validator.Safe(input).Input("photo"));
        input["value"] = "foobar"; Assert.Equal(0, validator.Validate(input).Count);
        input["value"] = "barfoo"; Assert.Single(validator.Validate(input).Get("value"));
    }

    private sealed class FixtureClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
}
