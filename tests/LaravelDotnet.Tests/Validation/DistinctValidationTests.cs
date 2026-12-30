using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// ValidationValidatorTest::testValidateDistinct/testValidateDistinctForTopLevelArrays.
public sealed class DistinctValidationTests
{
    [Theory]
    [InlineData("{\"foo\":[\"foo\",\"foo\"]}", "foo.*", "distinct", "foo.0,foo.1")]
    [InlineData("{\"foo\":[\"à\",\"À\"]}", "foo.*", "distinct:ignore_case", "foo.0,foo.1")]
    [InlineData("{\"foo\":[\"f/oo\",\"F/OO\"]}", "foo.*", "distinct:ignore_case", "foo.0,foo.1")]
    [InlineData("{\"foo\":[\"1\",\"11\"]}", "foo.*", "distinct:ignore_case", "")]
    [InlineData("{\"foo\":[\"foo\",\"bar\"]}", "foo.*", "distinct", "")]
    [InlineData("{\"foo\":{\"bar\":{\"id\":1},\"baz\":{\"id\":1}}}", "foo.*.id", "distinct", "foo.bar.id,foo.baz.id")]
    [InlineData("{\"foo\":{\"bar\":{\"id\":\"qux\"},\"baz\":{\"id\":\"QUX\"}}}", "foo.*.id", "distinct", "")]
    [InlineData("{\"foo\":{\"bar\":{\"id\":\"qux\"},\"baz\":{\"id\":\"QUX\"}}}", "foo.*.id", "distinct:ignore_case", "foo.bar.id,foo.baz.id")]
    [InlineData("{\"cat\":[{\"prod\":[{\"id\":1}]},{\"prod\":[{\"id\":1}]}]}", "cat.*.prod.*.id", "distinct", "cat.0.prod.0.id,cat.1.prod.0.id")]
    [InlineData("{\"cat\":[{\"prod\":[{\"id\":1}]},{\"prod\":[{\"id\":2}]}]}", "cat.*.prod.*.id", "distinct", "")]
    [InlineData("{\"foo\":[\"0100\",\"100\"]}", "foo.*", "distinct", "foo.0,foo.1")]
    [InlineData("{\"foo\":[\"0100\",\"100\"]}", "foo.*", "distinct:strict", "")]
    [InlineData("{\"foo\":[\"bar\",1,\"1.0\"]}", "foo.*", "distinct", "foo.1,foo.2")]
    [InlineData("{\"foo\":[\"bar\",\"baz\",true]}", "foo.*", "distinct", "foo.0,foo.1,foo.2")]
    [InlineData("{\"foo\":[\"bar\",\"K\",\"k\"]}", "foo.*", "distinct:ignore_case", "foo.1,foo.2")]
    [InlineData("{\"users\":[{\"name\":[\"John\"]},{\"name\":[\"john\"]}]}", "users.*.name", "distinct:ignore_case", "")]
    [InlineData("{\"foo\":{\"\":{\"bar\":{\"a\":\"baz\",\"b\":\"baz\"}}}}", "foo.*.bar.*", "distinct", "foo..bar.a,foo..bar.b")]
    [InlineData("{\"foo\":[\"99999999999999999999\",\"099999999999999999999\",\"1e400\",\"2e400\"]}", "foo.*", "distinct", "")]
    [InlineData("{\"foo\":[\"99999999999999999999\",1e20,\"1e400\",1e400]}", "foo.*", "distinct", "foo.0,foo.1,foo.2,foo.3")]
    [InlineData("[\"bar\",\"foo\",\"foo\"]", "*", "distinct", "1,2")]
    [InlineData("[{\"foo\":1},{\"foo\":1}]", "*.foo", "distinct", "0.foo,1.foo")]
    [InlineData("[{\"foo\":\"a\"},{\"foo\":\"A\"}]", "*.foo", "distinct:ignore_case", "0.foo,1.foo")]
    [InlineData("{\"foo\":[1,1.0,\"1\"]}", "foo.*", "distinct:strict", "")]
    [InlineData("{\"foo\":[\"𐐀\",\"𐐨\"]}", "foo.*", "distinct:ignore_case", "foo.0,foo.1")]
    [InlineData("{\"foo\":[\"a\",true]}", "foo.*", "distinct:ignore_case", "foo.1")]
    [InlineData("{\"foo\":[null,false]}", "foo.*", "nullable|distinct", "foo.1")]
    [InlineData("{\"foo\":[[],[]]}", "foo.*", "distinct:strict", "foo.0,foo.1")]
    public void ReportsExactDuplicatePaths(string json, string attribute, string rule, string expected)
    {
        using var input = JsonDocument.Parse(json); var validator = new JsonValidator(new Dictionary<string, string> { [attribute] = rule });
        var errors = validator.Validate(input.RootElement);
        Assert.Equal(expected.Length == 0 ? Array.Empty<string>() : expected.Split(','), errors.Keys);
        foreach (var key in errors.Keys) Assert.Equal($"The {key} field has a duplicate value.", errors.First(key));
    }
    [Fact]
    public void SeparatePatternsAndRepeatedValidationsDoNotShareCandidateCaches()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["foo.*"] = "distinct", ["bar.*"] = "distinct" });
        using var duplicates = JsonDocument.Parse("{\"foo\":[\"foo\",\"foo\"],\"bar\":[\"bar\",\"baz\"]}");
        Assert.Equal(new[] { "foo.0", "foo.1" }, validator.Validate(duplicates.RootElement).Keys);
        using var unique = JsonDocument.Parse("{\"foo\":[\"foo\",\"bar\"],\"bar\":[\"foo\",\"bar\"]}");
        Assert.Equal(0, validator.Validate(unique.RootElement).Count);
    }
    [Fact]
    public void NumericOverflowRegressionAlsoPreservesForbiddenStringComparisons()
    {
        using var input = JsonDocument.Parse("{\"value\":\"1e400\"}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "not_in:2e400" });
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
    }
}
