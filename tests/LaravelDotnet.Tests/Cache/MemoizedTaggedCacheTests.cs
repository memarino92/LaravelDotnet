using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public class MemoizedTaggedCacheTests
{
    [Fact]
    public void MutationsInvalidateMemoizedValuesIncludingFailedConditionalWrites()
    {
        var cache = new CacheRepository(new());
        var live = cache.Tags("foo");
        var memo = cache.CreateMemoizedStore().Tags("foo");
        live.Put("name", "Tim");
        Assert.Equal("Tim", memo.Get("name"));
        memo.Put("name", "Taylor");
        Assert.Equal("Taylor", memo.Get("name"));
        live.Put("name", "Abigail");
        Assert.True(memo.Touch("name", TimeSpan.FromMinutes(1)));
        Assert.Equal("Abigail", memo.Get("name"));
        live.Put("name", "Jess");
        Assert.False(memo.Add("name", "Adam"));
        Assert.Equal("Jess", memo.Get("name"));
        Assert.True(memo.Forget("name"));
        Assert.Null(memo.Get("name"));
    }

    [Fact]
    public void BatchAndCounterWritesUseTheSameNamespaceAsLiveReads()
    {
        var cache = new CacheRepository(new());
        var memo = cache.CreateMemoizedStore().Tags("foo");
        Assert.Null(memo.Get("count"));
        Assert.True(memo.PutMany(new Dictionary<string, object?> { ["count"] = 1L, ["other"] = "value" }));
        Assert.Equal(1L, memo.Get("count"));
        Assert.Equal(2L, memo.Increment("count"));
        Assert.Equal(2L, memo.Get("count"));
        Assert.Equal(1L, memo.Decrement("count"));
        Assert.Equal(1L, cache.Tags("foo").Get("count"));
        Assert.Equal("value", cache.Tags("foo").Get("other"));
        Assert.Null(cache.Get("count"));
    }

    [Fact]
    public void MemoizesWithinEachTagSetAndRefreshesAfterTagInvalidation()
    {
        var cache = new CacheRepository(new());
        var memo = cache.CreateMemoizedStore();
        var view = memo.Tags("foo", "bar");
        Assert.Same(view, memo.Tags(["foo", "bar"]));
        cache.Tags("foo", "bar").Put("name", "Tim");
        Assert.Equal("Tim", view.Get("name"));
        cache.Tags("foo", "bar").Put("name", "Taylor");
        Assert.Equal("Tim", view.Get("name"));
        Assert.Null(memo.Tags("bar", "foo").Get("name"));
        cache.Tags("bar").Clear();
        Assert.Null(view.Get("name"));
    }

    [Fact]
    public void BulkReadsPreserveKeysAndApplyDefaultsPerCall()
    {
        var cache = new CacheRepository(new());
        var memo = cache.CreateMemoizedStore().Tags("foo");
        cache.Tags("foo").Put("0", "cached");
        Assert.Equal("cached", memo.Get("0"));
        cache.Tags("foo").Put("1", "new");
        var result = memo.GetMultiple(["1", "0", "2"], "first");
        Assert.Equal(new[] { "1", "0", "2" }, result.Keys);
        Assert.Equal(new[] { "new", "cached", "first" }, result.Values);
        Assert.Equal("second", memo.Many(new Dictionary<string, object?> { ["2"] = "second" })["2"]);
    }
}
