using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class CollectionTests
{
    [Fact]
    public void MakeAcceptsNullScalarsListsAndKeyedCollections()
    {
        Assert.True(new Collection().IsEmpty);
        Assert.Empty(Collection.Make(null).All());
        Assert.Empty(Collection.Make());
        Assert.Equal("foo", Collection.Make("foo").All()["0"]);
        var list = new Collection(new[] { "foo", "bar" });
        Assert.True(list.IsNotEmpty);
        Assert.Equal(2, list.Count);
        Assert.Equal(new[] { "0", "1" }, list.Select(pair => pair.Key));
        var first = Collection.Make(new Dictionary<string, object?> { ["foo"] = "bar" });
        Assert.Equal(first.All(), Collection.Make(first).All());
        Assert.Equal("bar", Collection.Make(first).All()["foo"]);
        Assert.Equal(new object?[] { 1, 2, 3 }, Collection.Make(Enumerable.Range(1, 3)).All().Values);
    }

    [Fact]
    public void ArraysInTheSourceAndReturnedItemsAreIndependent()
    {
        var nested = new object?[] { 1 };
        var collection = Collection.Make(new Dictionary<string, object?> { ["nested"] = nested });
        nested[0] = 2;
        Assert.IsType<object?[]>(collection.All()["nested"])[0] = 3;
        Assert.Equal(1, Assert.Single(Assert.IsType<object?[]>(Assert.Single(collection).Value)));
    }
}
