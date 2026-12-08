using LaravelDotnet.Configuration;
using Xunit;

namespace LaravelDotnet.Tests.Configuration;

// Ported from tests/Config/RepositoryTest.php at the commit in tools/upstream.json.
public class ConfigRepositoryTests
{
    private readonly ConfigRepository config = new(new Dictionary<string, object?>
    {
        ["foo"] = "bar", ["null"] = null, ["boolean"] = true, ["integer"] = 1, ["float"] = 1.1,
        ["x"] = new Dictionary<string, string> { ["z"] = "zoo" },
        ["a.b"] = "c", ["a"] = new Dictionary<string, string> { ["b.c"] = "d" },
        ["array"] = new[] { "aaa", "zzz" }
    });

    [Theory]
    [InlineData("foo", "bar")]
    [InlineData("a.b", "c")]
    [InlineData("a.b.c", null)]
    [InlineData("x.z", "zoo")]
    [InlineData("x.y.z", null)]
    [InlineData(".", null)]
    [InlineData("array.0", "aaa")]
    [InlineData("array.1", "zzz")]
    [InlineData("array.01", null)]
    [InlineData("array.2", null)]
    public void LooksUpExactKeysThenTraversesSegments(string key, string? expected)
        => Assert.Equal(expected, config[key]);

    [Fact]
    public void DistinguishesNullFromMissingAndEvaluatesDefaultsOnlyWhenNeeded()
    {
        Assert.True(config.Has("null"));
        Assert.Null(config.Get("null", "fallback"));
        Assert.Null(config.GetOrElse("null", () => throw new InvalidOperationException()));
        Assert.False(config.Has("NULL"));
        Assert.Equal("fallback", config.GetOrElse("missing", () => "fallback"));
    }

    [Fact]
    public void GetsManyWithIndependentDefaultsAndRepeatedKeys()
    {
        Assert.Equal(2, config.GetMany(["foo", "missing", "foo"]).Count);
        var results = config.GetMany(new Dictionary<string, object?>
        {
            ["x.y"] = "default", ["x.z"] = "default", ["null"] = "default"
        });
        Assert.Equal("default", results["x.y"]);
        Assert.Equal("zoo", results["x.z"]);
        Assert.Null(results["null"]);
    }

    [Fact]
    public void ReadsTypedValuesAndRejectsMismatches()
    {
        Assert.Equal("c", config.GetValue<string>("a.b"));
        Assert.True(config.GetValue<bool>("boolean"));
        Assert.Equal(1, config.GetValue<int>("integer"));
        Assert.Equal(1.1, config.GetValue<double>("float"));
        Assert.Equal(10, config.GetValue("missing", 10));
        Assert.Contains("[a.b]", Assert.Throws<InvalidOperationException>(() => config.GetValue<bool>("a.b")).Message);
        Assert.Throws<InvalidOperationException>(() => config.GetValue<double>("integer"));
        Assert.Throws<InvalidOperationException>(() => config.GetValue("null", 10));
    }

    [Fact]
    public void IsolatesNestedMapsAndListsOnConstructionAndRead()
    {
        var values = new[] { "original" };
        var repository = new ConfigRepository(new Dictionary<string, object?> { ["list"] = values });
        values[0] = "changed";
        var snapshot = repository.All();
        Assert.IsType<object?[]>(snapshot["list"])[0] = "changed";
        Assert.Equal("original", repository["list.0"]);
    }
}
