using LaravelDotnet.Database.Eloquent;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class EloquentModelTests
{
    private sealed class User : Model { }
    private sealed class FillableUser : Model
    {
        protected override IReadOnlyCollection<string> Fillable => ["name", "options->enabled"];
    }
    private sealed class GuardedUser : Model
    {
        protected override IReadOnlyCollection<string> Guarded => ["admin"];
    }
    private sealed class OpenUser : Model
    {
        protected override IReadOnlyCollection<string> Guarded => [];
    }

    [Fact]
    public void AppliesFillableAndGuardedMassAssignmentRules()
    {
        var values = new Dictionary<string, object?> { ["name"] = "Taylor", ["admin"] = true };
        Assert.Throws<MassAssignmentException>(() => new User().Fill(values));
        var fillable = new FillableUser();
        fillable.Fill(values);
        Assert.Equal("Taylor", fillable["name"]);
        Assert.Null(fillable["admin"]);
        Assert.True(fillable.IsFillable("options->enabled"));
        var guarded = new GuardedUser();
        guarded.Fill(values);
        Assert.Null(guarded["admin"]);
        Assert.False(guarded.IsFillable("ADMIN"));
        var open = new OpenUser();
        Assert.True(open.IsFillable("admin"));
        Assert.False(open.IsFillable("_internal"));
        Assert.False(open.IsFillable("nested.value"));
        open.ForceFill(values);
        Assert.Equal(true, open["admin"]);
    }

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
