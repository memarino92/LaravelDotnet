using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public class QueueCacheStoreRegistryTests
{
    [Fact]
    public void StableNamesResolveTheSameStoreAndRespectTheDefault()
    {
        var first = new ArrayCacheStore(); var second = new ArrayCacheStore();
        var registry = new CacheStoreRegistry(new CacheRepository(first));
        registry.Register("jobs", new CacheRepository(second));
        Assert.Same(first, registry.Store().Store); Assert.Equal("array", registry.FindName(first));
        registry.DefaultStore = "jobs";
        Assert.Same(second, registry.Store().Store); Assert.Equal("jobs", registry.FindName(second));
        Assert.Equal("array", registry.FindName(first)); Assert.Null(registry.FindName(new ArrayCacheStore()));
        Assert.Throws<KeyNotFoundException>(() => registry.Store("missing"));
    }
}
