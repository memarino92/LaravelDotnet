using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public class NumericValidationTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "numeric-validation.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var row in document.RootElement.EnumerateArray())
        {
            var input = row.GetProperty("input").GetString()!;
            foreach (var rule in row.EnumerateObject().Where(property => property.Name != "input"))
                yield return [input, rule.Name, rule.Value.GetBoolean()];
        }
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesLaravelNumericRule(string input, string rule, bool expected)
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = rule });
        using var document = JsonDocument.Parse("{\"value\":" + input + "}");
        Assert.Equal(expected, validator.Validate(document.RootElement).Count == 0);
    }
}
