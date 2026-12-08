using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class CollectionTests
{
    [Fact]
    public void MapPreservesKeysAndLeavesTheOriginalValuesIntact()
    {
        var data = new Collection(new[] { 1, 2, 3 });
        Assert.Equal(new object?[] { 2, 4, 6 }, data.Map(value => (int)value! * 2).All().Values);
        Assert.Equal(new object?[] { 1, 2, 3 }, data.All().Values);
        var names = new Collection(new { first = "taylor", last = "otwell" });
        var mapped = names.Map((value, key) => key + "-" + Str.Reverse((string)value!));
        Assert.Equal(new[] { "first", "last" }, mapped.Keys().All().Values);
        Assert.Equal(new[] { "first-rolyat", "last-llewto" }, mapped.All().Values);
    }

    [Fact]
    public void FilterPreservesKeysUntilValuesReindexesTheResult()
    {
        var data = new Collection(new object?[] { "", "Hello", "", "World" });
        var kept = data.Filter();
        Assert.Equal(new[] { "1", "3" }, kept.Keys().All().Values);
        Assert.Equal(new[] { "0", "1" }, kept.Values().All().Keys);
        Assert.Equal(new[] { "Hello", "World" }, kept.Values().All().Values);
        var mixed = new Collection(new object?[] { 1, 2, 3, null, false, "", 0, Array.Empty<object>(), "0" });
        Assert.Equal(new object?[] { 1, 2, 3 }, mixed.Filter().All().Values);
        var names = new Collection(new { id = 1, first = "Hello", second = "World" });
        Assert.Equal(new[] { "first", "second" }, names.Filter((_, key) => key != "id").All().Keys);
        Assert.Equal("second", Assert.Single(names.Filter(value => Equals(value, "World"))).Key);
    }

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
