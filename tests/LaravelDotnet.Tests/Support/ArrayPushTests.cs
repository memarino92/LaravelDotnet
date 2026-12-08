using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayPushTests
{
    [Fact]
    public void AppendsAtNestedAndMissingPathsAndReturnsTheInput()
    {
        var items = new Dictionary<string, object?> { ["tags"] = new[] { "php" } };
        Assert.Same(items, Arr.Push(items, "office.furniture", "Desk"));
        Arr.Push(items, "office.furniture", "Chair", "Lamp");
        Assert.Equal(new[] { "Desk", "Chair", "Lamp" }, Arr.Array(items, "office.furniture").Values);
        Assert.Same(items, Arr.Push(items, "tags", "laravel", "symfony"));
        Assert.Equal(new[] { "php", "laravel", "symfony" }, Arr.Array(items, "tags").Values);
        Assert.Same(items, Arr.Push(items, "missing", "first"));
        Assert.Equal("first", Arr.Get(items, "missing.0"));
    }

    [Fact]
    public void NullPathAppendsToTheRoot()
    {
        var items = new Dictionary<string, object?>();
        Arr.Push(items, null, "Chris", "Nuno");
        Arr.Push(items, null, "Taylor");
        Assert.Equal(new[] { "Chris", "Nuno", "Taylor" }, items.Values);
        items["8"] = "eight";
        Arr.Push(items, null, "nine");
        Assert.Equal("nine", items["9"]);
    }

    [Fact]
    public void RejectsScalarTargetWithoutChangingIt()
    {
        var items = new Dictionary<string, object?> { ["foo"] = new Dictionary<string, object?> { ["bar"] = false } };
        Assert.Contains("[foo.bar] must be an array", Assert.Throws<ArgumentException>(() => Arr.Push(items, "foo.bar", "baz")).Message);
        Assert.Equal(false, Arr.Get(items, "foo.bar"));
    }
}
