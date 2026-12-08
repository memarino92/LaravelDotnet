using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayFilterTests
{
    [Fact]
    public void WherePreservesTheKeysOfMatchingValues()
    {
        var result = Arr.Where(new object[] { 100, "200", 300, "400", 500 }, (value, _) => value is string);
        Assert.Equal(new[] { "1", "3" }, result.Keys);
        Assert.Equal(new object?[] { "200", "400" }, result.Values);
        Assert.Single(Arr.Where(result, (_, key) => key == "3"));
    }

    [Fact]
    public void WhereNotNullKeepsFalseyValuesAndObjectReferences()
    {
        var instance = new object();
        Func<object?> callback = () => null;
        var result = Arr.WhereNotNull(new object?[] { null, 1, "string", 0.0, false, Array.Empty<object>(), instance, callback });
        Assert.Equal(new object?[] { 1, "string", 0.0, false, Array.Empty<object>(), instance, callback }, result.Values);
        Assert.Equal(new object?[] { 0, false, "", Array.Empty<object>() },
            Arr.WhereNotNull(new object?[] { null, 0, false, "", null, Array.Empty<object>() }).Values);
        Assert.Equal(new object?[] { 1, 2, 3 }, Arr.WhereNotNull(new[] { 1, 2, 3 }).Values);
        Assert.Empty(Arr.WhereNotNull(new object?[3]));
        var alternating = Arr.WhereNotNull(new string?[] { "a", null, "b", null, "c" });
        Assert.Equal(new[] { "0", "2", "4" }, alternating.Keys);
        Assert.Equal(new object?[] { "a", "b", "c" }, alternating.Values);
    }
}
