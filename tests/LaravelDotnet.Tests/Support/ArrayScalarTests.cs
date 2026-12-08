using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayScalarTests
{
    [Fact]
    public void ReadsTypedValuesAndDefaultsForMissingKeys()
    {
        var data = new Dictionary<string, object?> { ["string"] = "foo bar", ["integer"] = 1234, ["float"] = 12.34, ["boolean"] = true };
        Assert.Equal("foo bar", Arr.String(data, "string"));
        Assert.Equal("default", Arr.String(data, "missing", "default"));
        Assert.Equal(1234, Arr.Integer(data, "integer"));
        Assert.Equal(999, Arr.Integer(data, "missing", 999));
        Assert.Equal(12.34, Arr.Float(data, "float"));
        Assert.Equal(56.78, Arr.Float(data, "missing", 56.78));
        Assert.True(Arr.Boolean(data, "boolean"));
        Assert.True(Arr.Boolean(data, "missing", true));
    }

    [Fact]
    public void RejectsMismatchedTypesAndPresentNull()
    {
        var data = new Dictionary<string, object?> { ["string"] = "123", ["integer"] = 1234, ["empty"] = null };
        Assert.Contains("[integer] must be a string", Assert.Throws<ArgumentException>(() => Arr.String(data, "integer")).Message);
        Assert.Contains("[string] must be an integer", Assert.Throws<ArgumentException>(() => Arr.Integer(data, "string")).Message);
        Assert.Contains("[string] must be a float", Assert.Throws<ArgumentException>(() => Arr.Float(data, "string")).Message);
        Assert.Contains("[string] must be a boolean", Assert.Throws<ArgumentException>(() => Arr.Boolean(data, "string")).Message);
        Assert.Throws<ArgumentException>(() => Arr.Float(data, "integer"));
        Assert.Throws<ArgumentException>(() => Arr.Boolean(data, "empty", false));
    }
}
