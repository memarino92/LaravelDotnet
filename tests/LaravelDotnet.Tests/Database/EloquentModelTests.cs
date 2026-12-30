using LaravelDotnet.Database.Eloquent;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class EloquentModelTests
{
    private sealed class User : Model { }

    [Fact]
    public void TracksDirtyAttributesWithLaravelNumericEquivalence()
    {
        var model = new User();
        model.ForceFill(new Dictionary<string, object?> { ["foo"] = "1", ["bar"] = 2, ["baz"] = 3 }).SyncOriginal();
        model["foo"] = 1;
        model["bar"] = 20;
        model["baz"] = 30;
        Assert.True(model.IsDirty());
        Assert.False(model.IsDirty("foo"));
        Assert.True(model.IsDirty("bar", "baz"));
        Assert.Equal(new[] { "bar", "baz" }, model.GetDirty().Keys);
        model.SyncChanges().SyncOriginal();
        Assert.True(model.IsClean());
        Assert.True(model.WasChanged("bar"));
        Assert.Equal(20, model.GetOriginal("bar"));
    }

    [Fact]
    public void DistinguishesNullZeroAndMissingAttributes()
    {
        var model = new User();
        model.SetRawAttributes(new Dictionary<string, object?> { ["number"] = null }, sync: true);
        Assert.True(model.IsClean());
        model["number"] = 0;
        Assert.True(model.IsDirty("number"));
        model["new"] = null;
        Assert.True(model.IsDirty("new"));
        model.SyncOriginalAttribute("number");
        Assert.False(model.IsDirty("number"));
        Assert.Equal("fallback", model.GetOriginal("missing", "fallback"));
    }
}
