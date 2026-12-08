using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayFindTests
{
    [Theory]
    [InlineData(false, 100, 100)]
    [InlineData(true, 300, 200)]
    public void FindsValuesOrEvaluatesFallback(bool last, int endpoint, int byKey)
    {
        int[] items = [100, 200, 300];
        object? Read(object input, Func<object?, string, bool>? predicate = null, object? fallback = null) =>
            last ? Arr.Last(input, predicate, fallback) : Arr.First(input, predicate, fallback);
        Assert.Null(Read(Array.Empty<int>()));
        Assert.Equal("foo", Read(Array.Empty<int>(), fallback: "foo"));
        Assert.Equal(endpoint, Read(items));
        Assert.Equal(200, Read(items, (value, _) => last ? (int)value! < 250 : (int)value! >= 150));
        Assert.Null(Read(items, (value, _) => (int)value! > 300));
        Assert.Equal("bar", Read(items, (value, _) => (int)value! > 300, "bar"));
        Assert.Equal(byKey, Read(items, (_, key) => key is "0" or "1"));
        Assert.Null(Read(new object?[] { null }, fallback: "missing"));
        Assert.Equal("baz", last ? Arr.LastOrElse(items, () => "baz", (_, _) => false) :
            Arr.FirstOrElse(items, () => "baz", (_, _) => false));
        Assert.Equal(endpoint, last ? Arr.LastOrElse(items, () => throw new Exception()) :
            Arr.FirstOrElse(items, () => throw new Exception()));
    }

    [Fact]
    public void ReadsOnlyTheFirstMatchingItemFromALazySequence()
    {
        static IEnumerable<int> Cursor() { yield return 7; throw new InvalidOperationException(); }
        Assert.Equal(7, Arr.First(Cursor()));
        Assert.Null(Arr.First(Cursor().Take(0)));
        Assert.Equal("missing", Arr.Last(null, fallback: "missing"));
    }
}
