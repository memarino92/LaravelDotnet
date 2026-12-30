using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// ValidationValidatorTest greater/less-than and inclusive comparison cases (JSON values).
public sealed class SizeComparisonValidationTests
{
    [Theory]
    [InlineData("{\"lhs\":15,\"rhs\":10}", "numeric|gt:rhs", true)]
    [InlineData("{\"lhs\":15,\"rhs\":\"string\"}", "numeric|gt:rhs", false)]
    [InlineData("{\"lhs\":15.0,\"rhs\":10}", "numeric|gt:rhs", true)]
    [InlineData("{\"lhs\":\"15\",\"rhs\":10}", "numeric|gt:rhs", true)]
    [InlineData("{\"lhs\":15}", "numeric|gt:rhs", false)]
    [InlineData("{\"lhs\":15.0}", "numeric|gt:10", true)]
    [InlineData("{\"lhs\":5,\"10\":1}", "numeric|gt:10", false)]
    [InlineData("{\"lhs\":15,\"10\":null}", "gt:10", true)]
    [InlineData("{\"lhs\":\"15\"}", "numeric|gt:10", true)]
    [InlineData("{\"lhs\":\"longer string\",\"rhs\":\"string\"}", "gt:rhs", true)]
    [InlineData("{\"lhs\":[\"string\"],\"rhs\":[1,\"string\"]}", "gt:rhs", false)]
    [InlineData("{\"lhs\":[\"string\"],\"rhs\":[1,\"string\"]}", "array|lt:rhs", true)]
    [InlineData("{\"lhs\":15,\"rhs\":10}", "numeric|lt:rhs", false)]
    [InlineData("{\"lhs\":15.0,\"rhs\":10}", "numeric|lt:rhs", false)]
    [InlineData("{\"lhs\":\"15\",\"rhs\":10}", "numeric|lt:rhs", false)]
    [InlineData("{\"lhs\":15}", "numeric|lt:rhs", false)]
    [InlineData("{\"lhs\":15.0}", "numeric|lt:10", false)]
    [InlineData("{\"lhs\":15,\"rhs\":15}", "numeric|gte:rhs", true)]
    [InlineData("{\"lhs\":15.0,\"rhs\":15}", "numeric|gte:rhs", true)]
    [InlineData("{\"lhs\":\"15\",\"rhs\":15}", "numeric|gte:rhs", true)]
    [InlineData("{\"lhs\":15}", "numeric|gte:15", true)]
    [InlineData("{\"lhs\":15,\"rhs\":15}", "numeric|lte:rhs", true)]
    [InlineData("{\"lhs\":15,\"rhs\":10}", "lte:rhs", false)]
    [InlineData("{\"lhs\":\"100000000000000000000000000001\",\"rhs\":\"100000000000000000000000000000\"}", "gt:rhs", true)]
    [InlineData("{\"lhs\":\"1.000000000000000000001\",\"rhs\":\"1\"}", "gt:rhs", true)]
    [InlineData("{\"lhs\":1}", "lt:1e1001", true)]
    [InlineData("{\"lhs\":\"1e1001\"}", "gt:1", false)]
    [InlineData("{\"lhs\":[1,2,3]}", "array|gt:2", false)]
    [InlineData("{\"lhs\":\"😀é\",\"rhs\":\"x\"}", "gt:rhs", true)]
    [InlineData("{\"lhs\":{\"a\":1},\"rhs\":[1,2]}", "array|lt:rhs", true)]
    [InlineData("{\"lhs\":{\"a\":1,\"a\":2},\"rhs\":{\"x\":1}}", "array|gt:rhs", false)]
    [InlineData("{\"lhs\":null}", "gte:missing", true)]
    [InlineData("{\"lhs\":true,\"rhs\":false}", "gt:rhs", true)]
    [InlineData("{\"lhs\":\"15\",\"rhs\":\"x\"}", "gt:rhs", true)]
    [InlineData("{\"lhs\":\"abc\",\"rhs\":\"1000\"}", "lt:rhs", true)]
    public void ComparesValuesSizesAndNumericThresholds(string json, string rule, bool expected)
    {
        using var input = JsonDocument.Parse(json);
        var errors = new JsonValidator(new Dictionary<string, string> { ["lhs"] = rule }).Validate(input.RootElement);
        Assert.Equal(expected, errors.Count == 0);
    }
    [Fact]
    public void NumericPromotionIsLocalToComparisonWithoutLeakingAcrossRuns()
    {
        using var input = JsonDocument.Parse("{\"lhs\":\"15\",\"rhs\":10}");
        var comparisonFirst = new JsonValidator(new Dictionary<string, string> { ["lhs"] = "gt:rhs|min:10" });
        Assert.Equal(new[] { "The lhs field must be at least 10 characters." }, comparisonFirst.Validate(input.RootElement).All());
        Assert.Equal(new[] { "The lhs field must be at least 10 characters." }, comparisonFirst.Validate(input.RootElement).All());
        var sizeFirst = new JsonValidator(new Dictionary<string, string> { ["lhs"] = "min:10|gt:rhs" });
        Assert.Equal("The lhs field must be at least 10 characters.", sizeFirst.Validate(input.RootElement).First());
        Assert.NotEmpty(sizeFirst.Validate(input.RootElement).All());
        var numeric = new JsonValidator(new Dictionary<string, string> { ["lhs"] = "numeric|gt:rhs|min:10" });
        Assert.Empty(numeric.Validate(input.RootElement).All());
    }
    [Fact]
    public void WildcardReferenceAndArrayMessagesUseResolvedPaths()
    {
        using var input = JsonDocument.Parse("{\"items\":[{\"min\":10,\"max\":5},{\"min\":10,\"max\":10}],\"lhs\":[],\"rhs\":[1]}");
        var errors = new JsonValidator(new Dictionary<string, string>
        { ["items.*.max"] = "gte:items.*.min", ["lhs"] = "array|gte:rhs" }).Validate(input.RootElement);
        Assert.Equal("The items.0.max field must be greater than or equal to items.0.min.", errors.First("items.0.max"));
        // Explicit rules run before appended wildcard expansions, so lhs has no numeric promotion yet.
        Assert.Equal("The lhs field must have rhs items or more.", errors.First("lhs"));
        Assert.Equal(new[] { "lhs", "items.0.max" }, errors.Keys);
        var arrayErrors = new JsonValidator(new Dictionary<string, string> { ["lhs"] = "array|gte:rhs" }).Validate(input.RootElement);
        Assert.Equal("The lhs field must have rhs items or more.", arrayErrors.First("lhs"));
    }
    [Theory]
    [InlineData("gt")]
    [InlineData("gte")]
    [InlineData("lt")]
    [InlineData("lte")]
    public void MissingParameterIsRejected(string rule) => Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["lhs"] = rule }));
}
