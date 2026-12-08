using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public class MemoizedCacheTests
{
    [Fact]
    public void MemoizesSingleReadsIncludingMissesWithinOneInstance()
    {
        var live = new CacheRepository(new());
        var memo = live.CreateMemoizedStore();
        live.Put("name", "Tim");
        Assert.Equal("Tim", memo.Get("name"));
        Assert.Null(memo.Get("missing"));
        live.Put("name", "Taylor");
        live.Put("missing", "present");
        Assert.Equal("Tim", memo.Get("name"));
        Assert.Equal("fallback", memo.Get("missing", "fallback"));
        Assert.Equal("Taylor", live.CreateMemoizedStore().Get("name"));
    }

    [Fact]
    public void BulkReadsMixMemoizedValuesMissesAndNewKeysInRequestOrder()
    {
        var live = new CacheRepository(new());
        var memo = live.CreateMemoizedStore();
        live.Put("name.0", "Tim");
        Assert.Equal(new object?[] { "Tim", null }, memo.GetMultiple(["name.0", "name.1"]).Values);
        live.Put("name.0", "changed");
        live.Put("name.1", "Taylor");
        live.Put("name.2", "Abigail");
        var result = memo.GetMultiple(["name.1", "name.2", "name.0"], "missing");
        Assert.Equal(new[] { "name.1", "name.2", "name.0" }, result.Keys);
        Assert.Equal(new[] { "missing", "Abigail", "Tim" }, result.Values);
        Assert.Equal("Abigail", memo.Get("name.2"));
        Assert.Null(memo.Get("name.1"));
    }
}
