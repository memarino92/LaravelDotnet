using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;
using LaravelDotnet.Queue;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LaravelDotnet.Tests.Bus;

public class ModelLifecycleTests
{
    [Fact]
    public void FactoryInitializesAfterFieldDefaultsAndBootsOnceWhileScopesConstrainQueries()
    {
        Model.ClearBootedModels(); Item.Boots = 0;
        var first = Model.Create<Item>(); var second = Model.Create<Item>();
        Assert.True(first.Initialized); Assert.True(second.Initialized); Assert.Equal(1, Item.Boots); Assert.True(Model.HasGlobalScope<Item>("visible"));
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE items(id INTEGER PRIMARY KEY,visible INTEGER); INSERT INTO items VALUES(1,1),(2,0)"; setup.ExecuteNonQuery(); }
        Assert.Single(new ModelQuery<Item>(db).Get()); Assert.Equal(2, new ModelQuery<Item>(db).WithoutGlobalScopes().Get().Count);
        Model.ClearBootedModels(); Assert.False(Model.HasGlobalScope<Item>("visible"));
    }
    [Fact]
    public void OriginalBootAndInitializationAssertionsReplayAcrossSnapshotWakeup()
    {
        Model.ClearBootedModels(); var assertions = new List<object[]>(); var model = Model.Create<BootedModel>();
        void True(bool value) { Assert.True(value); assertions.Add(["true", value]); }
        void False(bool value) { Assert.False(value); assertions.Add(["false", value]); }
        True(model.FooBar); True(model.ClassInitialized); True(model.TraitInitialized);
        foreach (var name in new[] { "foo_bar", "booted_attr_in_class", "booted_attr_in_trait" }) True(Model.HasGlobalScope<BootedModel>(name));
        Model.ClearBootedModels();
        foreach (var name in new[] { "foo_bar", "booted_attr_in_class", "booted_attr_in_trait" }) False(Model.HasGlobalScope<BootedModel>(name));
        var restored = Assert.IsType<BootedModel>(new QueueCommandSerializer().Capture(model).Restore());
        False(restored.FooBar); False(restored.ClassInitialized); False(restored.TraitInitialized);
        foreach (var name in new[] { "foo_bar", "booted_attr_in_class", "booted_attr_in_trait" }) True(Model.HasGlobalScope<BootedModel>(name));
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        var row = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.TryGetProperty("source", out var source) && source.GetString() == "testItCanRunModelBootsAndTraitInitializations");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
        Model.ClearBootedModels();
    }
    public class TraitBase : Model
    {
        public bool FooBar = false; public bool TraitInitialized = false;
        [Initialize] public void InitializeConvention() => FooBar = !FooBar;
        [Initialize] public void InitializeTrait() => TraitInitialized = !TraitInitialized;
        [Boot] public static void BootTrait() => AddGlobalScope<BootedModel>("booted_attr_in_trait", _ => { });
    }
    public sealed class BootedModel : TraitBase
    {
        public bool ClassInitialized = false;
        [Initialize] public void InitializeClass() => ClassInitialized = !ClassInitialized;
        public static void Boot() => AddGlobalScope<BootedModel>("foo_bar", _ => { });
        [Boot] public static void BootClass() => AddGlobalScope<BootedModel>("booted_attr_in_class", _ => { });
    }
    [Fact]
    public void QueueRestorationBypassesGlobalScopesAndHookFailuresKeepIdentity()
    {
        Model.ClearBootedModels();
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE items(id INTEGER PRIMARY KEY,visible INTEGER); INSERT INTO items VALUES(1,1),(2,0)"; setup.ExecuteNonQuery(); }
        var restored = Assert.IsType<Item>(new ModelIdentifierRestorer(_ => db).Restore(new ModelIdentifier(typeof(Item), 2, [], null)));
        Assert.Equal(2L, restored.GetKey()); Assert.True(restored.Initialized);
        var failure = new InvalidOperationException("initialize"); ThrowingInitialization.Failure = failure;
        Assert.Same(failure, Record.Exception(() => Model.Create<ThrowingInitialization>()));
        Model.ClearBootedModels();
    }
    public sealed class ThrowingInitialization : Model
    {
        public static Exception? Failure;
        [Initialize] public void InitializeFailure() => throw Failure!;
    }
    public sealed class Item : Model
    {
        public static int Boots; public bool Initialized = false;
        [Initialize] public void InitializeItem() => Initialized = !Initialized;
        [Boot] public static void BootItem() { Boots++; AddGlobalScope<Item>("visible", query => query.Where("visible", 1)); }
    }
}
