using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public class MemoizedTaggedCacheTests
{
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
