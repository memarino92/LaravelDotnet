using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public class TaggedCacheTests
{
    [Fact]
    public void ClearingOneTagInvalidatesAllOverlappingNamespaces()
    {
        var cache = new CacheRepository(new());
        var first = cache.Tags("bop", "zap");
        var second = cache.Tags("bam", "pow");
        first.Put("foo", "bar", TimeSpan.FromSeconds(10));
        second.Put("foo", "other");
        cache.Put("foo", "plain");
        Assert.Equal("bar", cache.Tags("bop", "zap").Get("foo"));
        Assert.Null(cache.Tags("zap", "bop").Get("foo"));
        Assert.True(cache.Tags("zap").Clear());
        Assert.Null(first.Get("foo"));
        Assert.Equal("other", second.Get("foo"));
        Assert.Equal("plain", cache.Get("foo"));
    }

    [Fact]
    public void SingleTagSupportsAbsoluteExpiration()
    {
        var clock = new ManualClock();
        var cache = new CacheRepository(new(clock));
        cache.Tags("bop").PutUntil("foo", "bar", clock.GetUtcNow().AddMinutes(10));
        Assert.Equal("bar", cache.Tags("bop").Get("foo"));
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Null(cache.Tags("bop").Get("foo"));
    }
}
