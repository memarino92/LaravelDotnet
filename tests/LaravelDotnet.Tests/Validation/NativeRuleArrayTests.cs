using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeRuleArrayTests
{
    [Fact]
    public void PipesRemainInsideParametersAndDeclarationsAreSnapshotted()
    {
        object[] entries = ["required", "in:red|blue,green"];
        var rules = new Dictionary<string, object[]> { ["items.*"] = entries };
        var validator = new FileValidator(rules);
        entries[1] = "in:changed";
        rules.Clear();
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["items"] = new[] { "red|blue", "green" } }).Count);
        var errors = validator.Validate(new Dictionary<string, object?> { ["items"] = new[] { "red", "blue" } });
        Assert.Equal(new[] { "items.0", "items.1" }, errors.ToDictionary().Keys);
    }

    [Fact]
    public void CallbacksPreserveOrderBailAndOriginalValues()
    {
        var calls = 0;
        var value = new object();
        var callback = new JsonValidationRule(context =>
        {
            calls++;
            Assert.Same(value, context.NativeValue);
            context.Fail("Callback failed.");
        });
        var validator = new FileValidator(new Dictionary<string, object[]> { ["x"] = ["bail", callback, callback] });
        Assert.Equal(new[] { "Callback failed." }, validator.Validate(new Dictionary<string, object?> { ["x"] = value }).All());
        Assert.Equal(1, calls);
    }

    [Fact]
    public void ArraysDoNotSplitBundlesAndRejectInvalidEntries()
    {
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, object[]> { ["x"] = ["required|string"] }));
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, object[]> { ["x"] = null! }));
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, object[]> { ["x"] = [null!] }));
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, object[]> { ["x"] = [42] }));
        Assert.Throws<ArgumentNullException>(() => new FileValidator((IReadOnlyDictionary<string, object[]>)null!));
        Assert.Equal(0, new FileValidator(new Dictionary<string, object[]> { ["x"] = [] }).Validate(new Dictionary<string, object?>()).Count);
        Assert.Equal(0, new FileValidator(new Dictionary<string, string> { ["x"] = "required|string" }).Validate(new Dictionary<string, object?> { ["x"] = "ok" }).Count);
    }
}
