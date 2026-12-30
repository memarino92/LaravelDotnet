using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ValidationExecutionTests
{
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void CanStopAfterFirstFailingField(bool stop, int count)
    {
        // ValidationValidatorTest::testFailOnFirstError.
        var validator = new JsonValidator(new Dictionary<string, string>
        {
            ["foo"] = "required|string", ["baz"] = "required", ["age"] = "required|min:31"
        }, options => options.StopOnFirstFailure = stop);
        var errors = validator.Validate(Parse("{\"foo\":\"bar\",\"age\":30}"));
        Assert.Equal(count, errors.Count);
        Assert.Equal("The baz field is required.", errors.First());
        Assert.Equal(!stop, errors.Has("age"));
    }

    [Fact]
    public void StopOnFirstFailureFinishesTheCurrentFieldUnlessItHasBail()
    {
        var rules = new Dictionary<string, string> { ["first"] = "integer|min:5", ["second"] = "required" };
        var input = Parse("{\"first\":\"abc\"}");
        var errors = new JsonValidator(rules, options => options.StopOnFirstFailure = true).Validate(input);
        Assert.Equal(2, errors.Count);
        Assert.Equal(new[] { "The first field must be an integer.", "The first field must be at least 5." }, errors.Get("first"));
        Assert.False(errors.Has("second"));
        rules["first"] = "bail|integer|min:5";
        Assert.Equal(1, new JsonValidator(rules, options => options.StopOnFirstFailure = true).Validate(input).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AfterCallbacksRunWithCurrentErrorsEvenWhenRulesFail(bool valid)
    {
        // ValidationValidatorTest::testAfterCallbacksAreCalledWithValidatorInstance.
        JsonValidationContext? received = null;
        var validator = new JsonValidator(new Dictionary<string, string> { ["foo"] = "same:baz" }, options =>
            options.After.Add(context => { received = context; context.Errors.Add("bar", "foo"); }));
        var errors = validator.Validate(Parse(valid ? "{\"foo\":\"bar\",\"baz\":\"bar\"}" : "{\"foo\":\"bar\",\"baz\":\"boom\"}"));
        Assert.NotNull(received);
        Assert.Same(errors, received.Errors);
        Assert.Equal(valid ? 1 : 2, errors.Count);
        Assert.Equal("foo", errors.First("bar"));
        Assert.Equal("bar", received.Input.GetProperty("foo").GetString());
    }

    [Fact]
    public void AfterCallbacksRunInOrderAndCanRemoveErrors()
    {
        var calls = new List<int>();
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "required" }, options =>
        {
            options.After.Add(context => { Assert.True(context.Errors.Has("value")); calls.Add(1); context.Errors.Forget("value"); });
            options.After.Add(context => { Assert.Equal(0, context.Errors.Count); calls.Add(2); context.Errors.Add("other", "business rule"); });
        });
        var errors = validator.Validate(Parse("{}"));
        Assert.Equal(new[] { 1, 2 }, calls);
        Assert.Equal(new[] { "other" }, errors.Keys);
        Assert.Equal("business rule", errors.First());
    }

    [Fact]
    public void AfterCallbacksStillRunAfterEarlyTerminationAndSeeCompletedExclusions()
    {
        JsonValidationContext? received = null;
        var validator = new JsonValidator(new Dictionary<string, string>
        {
            ["secret"] = "exclude", ["first"] = "required", ["second"] = "required"
        }, options =>
        {
            options.StopOnFirstFailure = true;
            options.After.Add(context => { received = context; context.Errors.Add("business", "invalid"); });
        });
        var errors = validator.Validate(Parse("{\"secret\":\"remove\"}"));
        Assert.Equal(new[] { "first", "business" }, errors.Keys);
        Assert.NotNull(received);
        Assert.False(received.Input.TryGetProperty("secret", out _));
    }

    [Theory]
    [InlineData("Validate")]
    [InlineData("ValidateOrThrow")]
    [InlineData("Validated")]
    public void EveryEntryPointRunsCallbacksOncePerInvocation(string method)
    {
        var count = 0;
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "string" }, options =>
            options.After.Add(_ => count++));
        var input = Parse("{\"value\":\"ok\"}");
        switch (method)
        {
            case "Validate": Assert.Equal(0, validator.Validate(input).Count); break;
            case "ValidateOrThrow": validator.ValidateOrThrow(input); break;
            case "Validated": Assert.Equal("ok", validator.Validated(input)["value"]); break;
        }
        Assert.Equal(1, count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThrowingEntryPointsIncludeCallbackFailures(bool extract)
    {
        var validator = new JsonValidator(new Dictionary<string, string>(), options =>
            options.After.Add(context => context.Errors.Add("business", "not permitted")));
        var exception = Assert.Throws<ValidationException>(() =>
        {
            if (extract) validator.Validated(Parse("{}"));
            else validator.ValidateOrThrow(Parse("{}"));
        });
        Assert.Equal(new[] { "not permitted" }, exception.Errors["business"]);
    }

    [Fact]
    public void CallbackExceptionsPropagateAndStopLaterCallbacks()
    {
        var expected = new InvalidOperationException("callback failed"); var later = false;
        var validator = new JsonValidator(new Dictionary<string, string>(), options =>
        {
            options.After.Add(_ => throw expected);
            options.After.Add(_ => later = true);
        });
        Assert.Same(expected, Assert.Throws<InvalidOperationException>(() => validator.Validate(Parse("{}"))));
        Assert.False(later);
    }

    [Fact]
    public void ConfigurationIsSnapshottedAndRunsKeepSeparateBagsAndInputSnapshots()
    {
        JsonValidationOptions? configuration = null; var contexts = new List<JsonValidationContext>();
        var validator = new JsonValidator(new Dictionary<string, string> { ["one"] = "required", ["two"] = "required" }, options =>
        {
            configuration = options;
            options.StopOnFirstFailure = true;
            options.After.Add(contexts.Add);
        });
        Assert.NotNull(configuration);
        configuration.StopOnFirstFailure = false;
        configuration.After.Clear();
        using (var document = JsonDocument.Parse("{\"extra\":\"first\"}"))
            Assert.Equal(1, validator.Validate(document.RootElement).Count);
        Assert.Equal(1, validator.Validate(Parse("{\"extra\":\"second\"}")).Count);
        Assert.Equal(2, contexts.Count);
        Assert.NotSame(contexts[0].Errors, contexts[1].Errors);
        contexts[0].Errors.Add("unique", "first run only");
        Assert.False(contexts[1].Errors.Has("unique"));
        Assert.Equal("first", contexts[0].Input.GetProperty("extra").GetString());
        Assert.Equal("second", contexts[1].Input.GetProperty("extra").GetString());
    }

    private static JsonElement Parse(string json) => JsonSerializer.Deserialize<JsonElement>(json);
}
