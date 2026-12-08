using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class FluentTests
{
    [Fact]
    public void NestedLookupAndScopeReadScalarsListsAndFallbacks()
    {
        var fluent = new Fluent(new Dictionary<string, object?>
        {
            ["user"] = new Dictionary<string, object?> { ["name"] = "taylor", ["age"] = null },
            ["user.name"] = "literal",
            ["authors"] = new Dictionary<string, object?> { ["taylor"] = new { products = new[] { "forge", "vapour", "spark" } } }
        });
        Assert.Equal("literal", fluent["user.name"]);
        Assert.Equal("taylor", fluent.Get("user.name"));
        Assert.Null(fluent.Get("user.age", "fallback"));
        Assert.Equal("taylor", fluent.Scope("user.name")["0"]);
        Assert.Equal("dayle", fluent.Scope("user.missing", "dayle")["0"]);
        Assert.Equal(new[] { "forge", "vapour", "spark" }, fluent.Scope("authors.taylor.products").ToDictionary().Values);
        Assert.Equal(new[] { "foo", "bar" }, fluent.Scope("missing", new[] { "foo", "bar" }).ToDictionary().Values);
        Assert.True(fluent.Scope("missing").IsEmpty);
    }

    [Fact]
    public void ConstructorFillAndIterationRetainLiteralAttributes()
    {
        static IEnumerable<KeyValuePair<string, object?>> Initial()
        {
            yield return new("name", "Taylor");
            yield return new("age", 25);
        }
        var fluent = new Fluent(Initial());
        Assert.Equal("Taylor", fluent["name"]);
        Assert.Equal("Default", fluent.Value("foo", "Default"));
        Assert.Null(fluent["foo"]);
        Assert.Same(fluent, fluent.Fill(new Dictionary<string, object?> { ["email"] = "john.doe@example.com", ["age"] = 30 }));
        Assert.Equal(new[] { "name", "age", "email" }, fluent.Select(pair => pair.Key));
        Assert.Equal(30, fluent.ToDictionary()["age"]);
        fluent["user.name"] = null;
        Assert.Null(fluent.Value("user.name", "Default"));
        Assert.True(fluent.Remove("user.name"));
        Assert.Equal("Default", fluent.Value("user.name", "Default"));
    }

    [Fact]
    public void EmptyStateAndExportedAttributesReflectIndependentSnapshots()
    {
        var fluent = new Fluent();
        Assert.True(fluent.IsEmpty);
        fluent["items"] = new[] { "first" };
        Assert.False(fluent.IsEmpty);
        Assert.IsType<object?[]>(fluent.ToDictionary()["items"])[0] = "changed";
        Assert.Equal("first", Assert.IsType<object?[]>(fluent["items"])[0]);
        Assert.True(fluent.Remove("items"));
        Assert.True(fluent.IsEmpty);
    }
}
