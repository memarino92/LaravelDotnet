using LaravelDotnet.Configuration;
using Xunit;

namespace LaravelDotnet.Tests.Configuration;

public class ConfigWriteTests
{
    // RepositoryTest::testSet, testSetArray, testOffsetSet, testOffsetUnset
    [Fact]
    public void CreatesAndReplacesPathsAndRetainsUnsetKeysAsNull()
    {
        var config = new ConfigRepository();
        config.SetMany(new Dictionary<string, object?> { ["key1"] = "value1", ["key4.bar.foo"] = "bar" });
        Assert.Equal("bar", config["key4.bar.foo"]);
        config["key1.child"] = 17;
        config[""] = "empty";
        Assert.Equal(17, config["key1.child"]);
        Assert.Equal("empty", config[""]);
        config.Unset("key4.bar");
        Assert.True(config.Has("key4.bar"));
        Assert.Null(config["key4.bar"]);
        Assert.False(config.Has("key4.bar.foo"));
    }

    // RepositoryTest::testPrepend, testPush, testPrependWithNewKey and testPushWithNewKey
    [Fact]
    public void CreatesListsAndMaintainsNumericOrder()
    {
        var config = new ConfigRepository();
        config.Push("array", "aaa");
        config.Push("array", "zzz");
        config.Prepend("array", "xxx");
        Assert.Equal(new object?[] { "xxx", "aaa", "zzz" }, config.GetValue<object?[]>("array"));
        config.Prepend("new", "first");
        Assert.Equal("first", config["new.0"]);
        config.Set("array.3", "end");
        config.Set("array.1", "changed");
        Assert.Equal("changed", config["array.1"]);
        Assert.Equal("end", config["array.3"]);
    }

    [Fact]
    public void PreservesSparseIndicesAndStringKeysWhenExtendingAnAssociativeArray()
    {
        var config = new ConfigRepository();
        config["bag.0"] = "start";
        config["bag.7"] = "sparse";
        config["bag.label"] = "keep";
        config.Push("bag", "tail");
        Assert.Equal("tail", config["bag.8"]);
        Assert.False(config.Has("bag.1"));
        config.Prepend("bag", "head");
        Assert.Equal("head", config["bag.0"]);
        Assert.Equal("sparse", config["bag.2"]);
        Assert.Equal("tail", config["bag.3"]);
        Assert.Equal("keep", config["bag.label"]);
    }

    [Fact]
    public void WritesADottedPathEvenWhenThereIsAnExactReadKey()
    {
        var config = new ConfigRepository(new Dictionary<string, object?> { ["a.b"] = "literal" });
        config.Set("a.b", "nested");
        Assert.Equal("literal", config["a.b"]);
        Assert.Equal("nested", config.GetValue<Dictionary<string, object?>>("a")["b"]);
    }

    [Fact]
    public void PreservesWritesFromConcurrentCallersAndRollsBackInvalidBatches()
    {
        var config = new ConfigRepository();
        Parallel.For(0, 50, i => config.Push("jobs", i));
        Assert.Equal(Enumerable.Range(0, 50), config.GetValue<object?[]>("jobs").Cast<int>().Order());
        KeyValuePair<string, object?>[] invalid = [new("partial", true), new(null!, 1)];
        Assert.Throws<ArgumentNullException>(() => config.SetMany(invalid));
        Assert.False(config.Has("partial"));
    }
}
