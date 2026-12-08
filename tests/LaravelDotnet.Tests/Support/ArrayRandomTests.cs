using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayRandomTests
{
    private static readonly Dictionary<string, object?> Items = new() { ["one"] = "foo", ["two"] = "bar", ["three"] = "baz" };

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void SamplesWithoutReplacementAndOptionallyPreservesKeys(int count)
    {
        Assert.Contains(Arr.Random(Items), Items.Values);
        var sample = Arr.Random(Items, count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(count, sample.Count);
        Assert.Equal(count, sample.Values.Distinct().Count());
        Assert.All(sample.Values, value => Assert.Contains(value, Items.Values));
        Assert.True(Arr.IsList(sample));
        var keyed = Arr.Random(Items, count, preserveKeys: true);
        Assert.Equal(count, keyed.Count);
        Assert.All(keyed, pair => Assert.Equal(Items[pair.Key], pair.Value));
    }

    [Fact]
    public void EmptySamplesAndOversizedRequests()
    {
        var empty = Array.Empty<int>();
        Assert.Empty(Arr.Random(empty, 0));
        Assert.Empty(Arr.Random(empty, "0"));
        Assert.Empty(Arr.Random(Items, -1));
        Assert.Throws<ArgumentException>(() => Arr.Random(empty));
        Assert.Throws<ArgumentException>(() => Arr.Random(empty, 1));
        Assert.Throws<ArgumentException>(() => Arr.Random(empty, 2));
    }

    [Fact]
    public void ShufflePreservesValuesAndLeavesTheSourceUntouched()
    {
        var input = Enumerable.Range('a', 26).ToArray();
        var first = Arr.Shuffle(input).Cast<int>().ToArray();
        var second = Arr.Shuffle(input).Cast<int>().ToArray();
        Assert.True(!first.SequenceEqual(input) || !second.SequenceEqual(input));
        Assert.False(first.SequenceEqual(second) && first.SequenceEqual(Arr.Shuffle(input).Cast<int>()));
        Assert.Equal(Enumerable.Range('a', 26), first.Order());
        Assert.Equal(Enumerable.Range('a', 26), input);
        Assert.Empty(Arr.Shuffle(Array.Empty<int>()));
    }
}
