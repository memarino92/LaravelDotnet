using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayFindTests
{
    [Fact]
    public void SoleReturnsTheUniqueMatchIncludingNull()
    {
        Assert.Equal("foo", Arr.Sole(new[] { "foo" }));
        Assert.Null(Arr.Sole(new object?[] { null }));
        Dictionary<string, object?>[] rows = [new() { ["name"] = "foo" }, new() { ["name"] = "bar" }];
        var match = Arr.Sole(rows, (row, _) => Equals(Arr.Get(row, "name"), "foo"));
        Assert.Equal(rows[0], Assert.IsType<Dictionary<string, object?>>(match));
    }

    [Fact]
    public void SoleDistinguishesMissingAndMultipleMatches()
    {
        Assert.Throws<KeyNotFoundException>(() => Arr.Sole(new[] { "foo" }, (value, _) => Equals(value, "baz")));
        var error = Assert.Throws<MultipleItemsFoundException>(() =>
            Arr.Sole(new[] { "baz", "foo", "baz" }, (value, _) => Equals(value, "baz")));
        Assert.Equal(2, error.Count);
    }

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
