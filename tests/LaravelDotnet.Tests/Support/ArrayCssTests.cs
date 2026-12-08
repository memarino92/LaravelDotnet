using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayCssTests
{
    [Fact]
    public void BuildsClassListsFromIndexedAndConditionalEntries()
    {
        Assert.Equal("font-bold mt-4", Arr.ToCssClasses(new[] { "font-bold", "mt-4" }));
        var classes = new Dictionary<string, object?>
        {
            ["0"] = "font-bold", ["1"] = "mt-4", ["ml-2"] = true, ["mr-2"] = false
        };
        Assert.Equal("font-bold mt-4 ml-2", Arr.ToCssClasses(classes));
        Assert.Equal("active", Arr.ToCssClasses("active"));
        Assert.Equal("", Arr.ToCssClasses(null));
    }

    [Fact]
    public void BuildsConditionalStyleListsWithOneTerminatorPerEntry()
    {
        Assert.Equal("font-weight: bold; margin-top: 4px;",
            Arr.ToCssStyles(new[] { "font-weight: bold", "margin-top: 4px;" }));
        var styles = new Dictionary<string, object?>
        {
            ["0"] = "font-weight: bold;", ["1"] = "margin-top: 4px",
            ["margin-left: 2px;"] = true, ["margin-right: 2px"] = false
        };
        Assert.Equal("font-weight: bold; margin-top: 4px; margin-left: 2px;", Arr.ToCssStyles(styles));
    }
}
