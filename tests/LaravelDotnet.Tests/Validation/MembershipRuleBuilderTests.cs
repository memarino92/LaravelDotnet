using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationInRuleTest / ValidationNotInRuleTest.
public sealed class MembershipRuleBuilderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FormatsStringsCollectionsAndEnums(bool exclude)
    {
        string Rule(params object?[] values) => exclude ? new NotInRule(values).ToString() : new InRule(values).ToString();
        var prefix = exclude ? "not_in:" : "in:";
        Assert.Equal(prefix + "\"Laravel\",\"Framework\",\"PHP\"", Rule("Laravel", "Framework", "PHP"));
        Assert.Equal(prefix + "\"Taylor\",\"Michael\",\"Tim\"", Rule(new Collection(new[] { "Taylor", "Michael", "Tim" })));
        Assert.Equal(prefix + "\"1\",\"2\",\"3\",\"4\"", Rule(new[] { 1, 2, 3, 4 }));
        Assert.Equal(prefix + "\"1\",\"2\",\"3\",\"4\"", Rule(new Values()));
        Assert.Equal(prefix + "\"draft\",\"published\"", Rule(new Dictionary<string, object?> { ["first"] = "draft", ["second"] = "published" }));
        Assert.Equal(prefix + "\"Life, the Universe and Everything\",\"this is a \"\"quote\"\"\"", Rule("Life, the Universe and Everything", "this is a \"quote\""));
        Assert.Equal(prefix + "\"a,b\nc,d\"", Rule("a,b\nc,d"));
        Assert.Equal(prefix + "\"done\",\"2\",\"One\"", Rule(Status.Done, IntegerStatus.Done, Pure.One));
        Assert.Equal(prefix + "\"\",\"1\",\"\"", Rule(null, true, false));
        Assert.Equal(prefix, Rule());
    }

    [Theory]
    [InlineData("foo", true)]
    [InlineData("bar", true)]
    [InlineData("baz", false)]
    [InlineData("Life, the Universe and Everything", true)]
    [InlineData("this is a \"quote\"", true)]
    [InlineData("a,b\nc,d", true)]
    public void QuotedDeclarationsValidateThroughExistingMembershipRules(string value, bool included)
    {
        object?[] values = ["foo", "bar", "Life, the Universe and Everything", "this is a \"quote\"", "a,b\nc,d"];
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { x = value }));
        var allow = new JsonValidator(new Dictionary<string, string> { ["x"] = "required|" + new InRule(values) });
        var deny = new JsonValidator(new Dictionary<string, string> { ["x"] = "required|" + new NotInRule(values) });
        Assert.Equal(!included, allow.Validate(input.RootElement).Has("x"));
        Assert.Equal(included, deny.Validate(input.RootElement).Has("x"));
    }

    [Theory]
    [InlineData(" 1", false)]
    [InlineData("1 ", false)]
    [InlineData("\t1", false)]
    [InlineData("1\n", false)]
    [InlineData("01", false)]
    [InlineData("+1", false)]
    [InlineData("1.0", false)]
    [InlineData("1e0", false)]
    [InlineData("1", true)]
    public void InclusionKeepsStrictSpellingWhileExclusionUsesNumericEquality(string value, bool included)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { x = value }));
        var allow = new JsonValidator(new Dictionary<string, string> { ["x"] = new InRule(1, 2, 3).ToString() });
        var deny = new JsonValidator(new Dictionary<string, string> { ["x"] = new NotInRule(1, 2, 3).ToString() });
        Assert.Equal(!included, allow.Validate(input.RootElement).Has("x"));
        Assert.True(deny.Validate(input.RootElement).Has("x"));
    }

    [Fact]
    public void CapturesCollectionValuesAtConstruction()
    {
        var values = new List<int> { 1, 2 };
        var allow = new InRule(values);
        var deny = new NotInRule(values);
        values.Add(3);
        Assert.Equal("in:\"1\",\"2\"", allow.ToString());
        Assert.Equal("not_in:\"1\",\"2\"", deny.ToString());
    }

    private sealed class Values : IArrayable { public object ToArrayValue() => new[] { 1, 2, 3, 4 }; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    private enum Status { [JsonStringEnumMemberName("done")] Done }
    private enum IntegerStatus { Done = 2 }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    private enum Pure { [JsonStringEnumMemberName("One")] One }
}
