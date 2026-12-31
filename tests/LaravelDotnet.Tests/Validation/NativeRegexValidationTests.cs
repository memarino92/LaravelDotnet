using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeRegexValidationTests
{
    [Fact]
    public async Task ReusableValidatorsKeepMatchBuffersIndependentAcrossConcurrentRuns()
    {
        var validator = new FileValidator(new Dictionary<string, object[]> { ["code"] = ["regex:/^(foo|bar)$/i", "not_regex:/^bar$/i"] });
        await Task.WhenAll(Enumerable.Range(0, 100).Select(i => Task.Run(() =>
        {
            var errors = validator.Validate(new Dictionary<string, object?> { ["code"] = i % 2 == 0 ? "FOO" : "BAR" });
            Assert.Equal(i % 2, errors.Count);
            if (errors.Count > 0) Assert.Equal("The code field format is invalid.", errors.First());
        })));
    }

    [Fact]
    public void TypeGuardsAndOptionalFieldsDeferPatternAndParameterFailures()
    {
        var validator = new FileValidator(new Dictionary<string, object[]> { ["code"] = ["regex"] });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?>()).Count);
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["code"] = "" }).Count);
        Assert.Equal(1, validator.Validate(new Dictionary<string, object?> { ["code"] = true }).Count);
        Assert.Equal("Validation rule regex requires at least 1 parameters.", Assert.Throws<ArgumentException>(() => validator.Validate(new Dictionary<string, object?> { ["code"] = "foo" })).Message);
        var nullable = new FileValidator(new Dictionary<string, object[]> { ["code"] = ["nullable", "regex"] });
        Assert.Equal(0, nullable.Validate(new Dictionary<string, object?> { ["code"] = null }).Count);
    }

    [Theory]
    [InlineData("regex")]
    [InlineData("not_regex")]
    public void CompileAndMatchErrorsFailBothRules(string rule)
    {
        foreach (var pattern in new[] { "/[/", "/foo/z", "/foo/u", "/\\C/u", "/(*LIMIT_MATCH=1)(a+)+$/" })
        {
            var validator = new FileValidator(new Dictionary<string, object[]> { ["code"] = [rule + ":" + pattern] });
            var value = pattern.Contains("LIMIT_MATCH", StringComparison.Ordinal) ? new string('a', 100) + "!" : "foo\udcff";
            Assert.Equal(1, validator.Validate(new Dictionary<string, object?> { ["code"] = value }).Count);
        }
    }
}
