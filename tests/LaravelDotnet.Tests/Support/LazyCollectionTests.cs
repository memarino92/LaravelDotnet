using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class LazyCollectionTests
{
    [Fact]
    public void ConvertingToLazySnapshotsTheOriginalEntries()
    {
        var rows = Collection.Range(1, 5);
        var lazy = rows.Lazy();
        rows.Push(6);
        Assert.Equal(new object?[] { 1, 2, 3, 4, 5 }, lazy.All().Values);
        Assert.Empty(LazyCollection.Make());
        var keyed = new Dictionary<string, object?> { ["a"] = 1, ["b"] = 2 };
        Assert.Equal(keyed, LazyCollection.Make(keyed).All());
        Assert.Equal(keyed, LazyCollection.Make(new Collection(keyed)).Collect().All());
    }

    [Fact]
    public void FactoryIsDeferredAndEagerFreezesItsCurrentValues()
    {
        var values = new List<int> { 1, 2, 3 };
        var calls = 0;
        var lazy = LazyCollection.FromFactory(() => { calls++; return values; });
        Assert.Equal(0, calls);
        var snapshot = lazy.Eager();
        Assert.Equal(1, calls);
        values.Add(4);
        Assert.Equal(new object?[] { 1, 2, 3 }, snapshot.All().Values);
        Assert.Equal(new object?[] { 1, 2, 3, 4 }, lazy.All().Values);
        Assert.Equal(2, calls);
        Assert.Equal("laravel", Assert.Single(LazyCollection.FromFactory(() => "laravel")).Value);
    }

    [Fact]
    public void FactoryStreamsRepeatedKeysAndMaterializationRetainsTheLastValue()
    {
        var lazy = LazyCollection.FromFactory(() => new[] {
            KeyValuePair.Create<string, object?>("a", 1), KeyValuePair.Create<string, object?>("b", 2),
            KeyValuePair.Create<string, object?>("a", 3) });
        Assert.Equal(new[] { "a", "b", "a" }, lazy.Select(pair => pair.Key));
        Assert.Equal(new Dictionary<string, object?> { ["a"] = 3, ["b"] = 2 }, new Collection(lazy).All());
    }
}
