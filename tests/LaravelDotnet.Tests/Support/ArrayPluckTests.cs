using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayPluckTests
{
    [Fact]
    public void PlucksNestedValuesFromMapsListsAndObjects()
    {
        object[] rows = [new { developer = new { name = "Taylor" } },
            new Dictionary<string, object?> { ["developer"] = new Dictionary<string, object?> { ["name"] = "Abigail" } }];
        Assert.Equal(new[] { "Taylor", "Abigail" }, Arr.Pluck(rows, "developer.name"));
        Assert.Equal(Arr.Pluck(rows, "developer.name"), Arr.PluckPath(rows, "developer", "name"));
        Assert.Equal(new object?[] { null, null }, Arr.Pluck(rows, "foo.bar"));
        var users = new[] { new { user = new[] { "taylor", "otwell" } }, new { user = new[] { "dayle", "rees" } } };
        Assert.Equal(new[] { "taylor", "dayle" }, Arr.Pluck(users, "user.0"));
        Assert.Equal(new[] { "otwell", "rees" }, Arr.PluckPath(users, "user", "1"));
    }

    [Fact]
    public void WildcardsPreserveGroupingAndMissingValues()
    {
        var rows = new object[] { new { users = new[] { new { first = "taylor", email = "taylorotwell@gmail.com" } } },
            new { users = new[] { new { first = "abigail" }, new { first = "dayle" } } } };
        var names = Arr.Pluck(rows, "users.*.first");
        Assert.Equal(new[] { "taylor" }, Assert.IsType<object?[]>(names[0]));
        Assert.Equal(new[] { "abigail", "dayle" }, Assert.IsType<object?[]>(names[1]));
        var emails = Arr.Pluck(rows, "users.*.email");
        Assert.Equal(new[] { "taylorotwell@gmail.com" }, Assert.IsType<object?[]>(emails[0]));
        Assert.Equal(new object?[] { null, null }, Assert.IsType<object?[]>(emails[1]));
    }
}
