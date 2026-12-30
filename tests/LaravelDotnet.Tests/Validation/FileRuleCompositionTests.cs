using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class FileRuleCompositionTests
{
    [Fact]
    public void AdditionalRulesAppendInOrderAndTypedCallbacksSurviveSnapshots()
    {
        var calls = new List<string>();
        var first = new JsonValidationRule(context => { calls.Add("first"); Assert.IsAssignableFrom<IFormFile>(context.NativeValue); context.Fail("First :attribute failure."); });
        var second = new JsonValidationRule(context => { calls.Add("second"); context.Fail("Second :attribute failure."); });
        var additional = new object[] { "extensions:txt", first };
        var policy = new FileValidationRule().Max(1).Rules(additional).Rules(second);
        var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["upload"] = policy });
        additional[0] = "extensions:png";
        policy.Rules("max:0");
        var errors = validator.Validate(new Dictionary<string, object?> { ["upload"] = Upload("file.txt") });
        Assert.Equal(new[] { "first", "second" }, calls);
        Assert.Equal(new[] { "First upload failure.", "Second upload failure." }, errors.All());
        Assert.Equal("file|max:1|extensions:txt|max:2|encoding:ASCII", new FileValidationRule().Max(1).Rules("extensions:txt").Rules("max:2", "encoding:ASCII").ToString());
        Assert.Throws<ArgumentNullException>(() => new FileValidationRule().Rules(null!));
        Assert.Throws<ArgumentException>(() => new FileValidationRule().Rules(new object()));
    }

    [Fact]
    public void StandalonePassesExecutesCallbacksAndBailStopsLaterConstraints()
    {
        var calls = 0;
        var failure = new JsonValidationRule(context => { calls++; context.Fail("No."); });
        Assert.False(new FileValidationRule().Rules(failure).Passes(Upload("file.txt")));
        Assert.Equal(1, calls);
        calls = 0;
        var policy = new FileValidationRule().Bail().Rules(failure, failure);
        Assert.False(policy.Passes(Upload("file.txt")));
        Assert.Equal(1, calls);
        calls = 0;
        Assert.False(policy.Passes("not a file"));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void OrdinaryImplicitNullableAndSometimesGuardsMatchTheSharedEngine()
    {
        var ordinaryCalls = 0;
        var implicitCalls = 0;
        var ordinary = new JsonValidationRule(_ => ordinaryCalls++);
        var implicitRule = new JsonValidationRule(context => { implicitCalls++; context.Fail("Implicit failure."); }, implicitRule: true);
        var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = new FileValidationRule().Nullable().Rules(ordinary, implicitRule, ordinary) });
        Assert.Equal("Implicit failure.", validator.Validate(new Dictionary<string, object?> { ["x"] = null }).First());
        Assert.Equal(0, ordinaryCalls); Assert.Equal(1, implicitCalls);
        var sometimes = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = new FileValidationRule().Sometimes().Rules(implicitRule) });
        Assert.Equal(0, sometimes.Validate(new Dictionary<string, object?>()).Count);
        Assert.Equal(1, implicitCalls);
        var nullableNestedPolicy = new FileValidator(new Dictionary<string, FileValidationRule>
        { ["x"] = new FileValidationRule().Nullable().Rules(PasswordValidationRule.Min(3).ToJsonRule()) });
        Assert.Equal(0, nullableNestedPolicy.Validate(new Dictionary<string, object?> { ["x"] = null }).Count);
        Assert.True(nullableNestedPolicy.Validate(new Dictionary<string, object?> { ["x"] = Upload("file.txt") }).Count > 0);
    }

    [Fact]
    public void RegisteredRulesSnapshotCallbacksAndExpandApplicationMessages()
    {
        FileValidationOptions? captured = null;
        var callback = new JsonValidationRule(context => context.Fail("Wrong prefix."));
        var validator = new FileValidator(new Dictionary<string, string> { ["uploads.*"] = "file|name_prefix:good" }, options =>
        {
            captured = options;
            options.CustomRules["Name_Prefix"] = callback;
            options.Attributes["uploads.*"] = "Document :position";
            options.Messages["name_prefix"] = ":attribute needs :prefix.";
            options.Replacers["name_prefix"] = context => context.Message.Replace(":prefix", context.Parameters[0]);
        });
        captured!.CustomRules["Name_Prefix"] = new JsonValidationRule(_ => throw new InvalidOperationException("Must snapshot."));
        var errors = validator.Validate(new Dictionary<string, object?> { ["uploads"] = new[] { Upload("bad.txt") } });
        Assert.Equal("Document 1 needs good.", errors.First());
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, string> { ["x"] = "missing_application_rule" }));
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, string>(), options => options.CustomRules["bad"] = null!));
    }

    [Fact]
    public void NativeValuesPreserveFilesAndDependentReferencesBindToTheirConcreteRows()
    {
        var first = Upload("first.txt"); var second = Upload("second.txt");
        var input = new Dictionary<string, object?>
        {
            ["documents"] = new[]
            {
                new Dictionary<string, object?> { ["file"] = first, ["reference"] = first },
                new Dictionary<string, object?> { ["file"] = second, ["reference"] = first }
            },
            ["literal.file"] = second
        };
        var seen = new List<string>();
        var validator = new FileValidator(new Dictionary<string, string> { ["documents.*.file"] = "file|different_upload:documents.*.reference" }, options =>
        {
            options.CustomRules["different_upload"] = new JsonValidationRule(context =>
            {
                Assert.Same(input, context.NativeInput);
                Assert.Equal(JsonValueKind.Null, context.Value.ValueKind);
                Assert.Same(second, context.GetNativeValue(@"literal\.file"));
                seen.Add(context.Parameters[0]!);
                if (ReferenceEquals(context.NativeValue, context.GetNativeValue(context.Parameters[0]!))) context.Fail("Duplicate :attribute.");
            }, dependent: true);
        });
        var errors = validator.Validate(input);
        Assert.Equal(new[] { "documents.0.reference", "documents.1.reference" }, seen);
        Assert.Equal(new[] { "documents.0.file" }, errors.ToDictionary().Keys);
        Assert.Equal("Duplicate documents.0.file.", errors.First());
    }

    [Fact]
    public void CsvParametersAndJsonBackedNativePathsKeepTheirOriginalSemantics()
    {
        using var metadata = JsonDocument.Parse("{\"rows\":[{\"code\":\"A\"}]}");
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "file|inspect:,\"a,b\"," }, options =>
        {
            options.CustomRules["inspect"] = new JsonValidationRule(context =>
            {
                Assert.Equal(new string?[] { null, "a,b", null }, context.Parameters);
                Assert.Equal("A", Assert.IsType<JsonElement>(context.GetNativeValue("metadata.rows.0.code")).GetString());
                Assert.Null(context.GetNativeValue("metadata.rows.00.code"));
                Assert.Null(context.GetNativeValue("absent"));
            });
        });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["x"] = Upload("file.txt"), ["metadata"] = metadata.RootElement }).Count);
        using var json = JsonDocument.Parse("{\"x\":\"value\"}");
        var jsonValidator = new JsonValidator(new Dictionary<string, string> { ["x"] = "inspect" }, options => options.CustomRules["inspect"] = new JsonValidationRule(context =>
        {
            Assert.Null(context.NativeValue); Assert.Null(context.NativeInput); Assert.Null(context.GetNativeValue("x"));
        }));
        Assert.Equal(0, jsonValidator.Validate(json.RootElement).Count);
    }

    private static IFormFile Upload(string name) => new FormFile(new MemoryStream([1]), 0, 1, "file", name);
}
