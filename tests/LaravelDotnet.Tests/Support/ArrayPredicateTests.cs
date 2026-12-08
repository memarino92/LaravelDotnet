using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayPredicateTests
{
    [Fact]
    public void EvaluatesEveryAndSomeAcrossMixedTypes()
    {
        static bool IsString(object? value, string key) => value is string;
        Assert.False(Arr.Every(new[] { 1, 2 }, IsString));
        Assert.False(Arr.Some(new[] { 1, 2 }, IsString));
        Assert.False(Arr.Every(new object[] { "foo", 2 }, IsString));
        Assert.True(Arr.Some(new object[] { "foo", 2 }, IsString));
        Assert.True(Arr.Every(new[] { "foo", "bar" }, IsString));
        Assert.True(Arr.Some(new[] { "foo", "bar" }, IsString));
        Assert.True(Arr.Every(Array.Empty<int>(), IsString));
        Assert.False(Arr.Some(Array.Empty<int>(), IsString));
    }

    [Fact]
    public void PreservesIterableKeysAndStopsOnceDecided()
    {
        static IEnumerable<KeyValuePair<string, object?>> Entries()
        {
            yield return new("first", 1);
            yield return new("second", 2);
        }
        Assert.True(Arr.Every(Entries(), (value, key) => key.Length > 0 && (int)value! > 0));
        Assert.True(Arr.Some(Entries(), (value, key) => key == "second" && Equals(value, 2)));
        static IEnumerable<int> One() { yield return 1; throw new InvalidOperationException(); }
        Assert.True(Arr.Some(One(), (_, key) => key == "0"));
        Assert.False(Arr.Every(One(), (_, key) => key != "0"));
    }
}
