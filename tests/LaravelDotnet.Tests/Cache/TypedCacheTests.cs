using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public class TypedCacheTests
{
    [Fact]
    public void NumericGettersAcceptStoredNumbersNumericStringsAndDefaults()
    {
        var cache = new CacheRepository(new());
        cache.Put("int", 123);
        cache.Put("float", 1.5);
        Assert.Equal(123, cache.Integer("int"));
        Assert.Equal(1.5, cache.Float("float"));
        Assert.Equal(456, cache.Integer("missing", 456));
        Assert.Equal(2.5, cache.Float("missing", 2.5));
        cache.Put("int", "123");
        cache.Put("float", "1.5");
        Assert.Equal(123, cache.Integer("int"));
        Assert.Equal(1.5, cache.Float("float"));
        Assert.Throws<ArgumentException>(() => cache.Integer("float"));
        cache.Put("foo", "bar");
        Assert.Contains("[foo] must be an integer", Assert.Throws<ArgumentException>(() => cache.Integer("foo")).Message);
        Assert.Contains("[foo] must be a float", Assert.Throws<ArgumentException>(() => cache.Float("foo")).Message);
    }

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
