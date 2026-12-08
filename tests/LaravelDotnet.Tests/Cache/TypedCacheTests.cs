using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public class TypedCacheTests
{
    [Fact]
    public void ReadsStringsBooleansAndArraysOrUsesMissDefaults()
    {
        var cache = new CacheRepository(new());
        cache.Put("text", "bar");
        cache.Put("flag", true);
        cache.Put("list", new[] { "bar", "baz" });
        Assert.Equal("bar", cache.String("text"));
        Assert.Equal("default", cache.String("foo", "default"));
        Assert.True(cache.Boolean("flag"));
        Assert.False(cache.Boolean("foo", false));
        Assert.Equal(new[] { "bar", "baz" }, cache.Array("list").Values);
        Assert.Equal(new[] { "default" }, cache.Array("foo", new[] { "default" }).Values);
    }

    [Fact]
    public void RejectsMismatchedStoredValuesEvenWithAFallback()
    {
        var cache = new CacheRepository(new());
        cache.Put("foo", 123);
        Assert.Contains("[foo] must be a string", Assert.Throws<ArgumentException>(() => cache.String("foo", "bar")).Message);
        cache.Put("foo", "bar");
        Assert.Contains("[foo] must be a boolean", Assert.Throws<ArgumentException>(() => cache.Boolean("foo")).Message);
        Assert.Contains("[foo] must be an array", Assert.Throws<ArgumentException>(() => cache.Array("foo")).Message);
    }
}
