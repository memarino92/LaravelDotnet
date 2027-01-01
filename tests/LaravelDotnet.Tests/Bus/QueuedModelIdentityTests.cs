using LaravelDotnet.Database.Eloquent;
using Xunit;
using LaravelDotnet.Queue;

namespace LaravelDotnet.Tests.Bus;

public class QueuedModelIdentityTests
{
    [Fact]
    public void QueueIdentityUsesPrimaryKeyConnectionAndValidLoadedRelationsWithoutRecursion()
    {
        var parent = new Record { ConnectionName = "jobs" }; parent.SetAttribute("id", 42);
        var child = new Record(); parent.SetRelation("Child", child); parent.SetRelation("synthetic", child);
        child.SetRelation("Parent", parent);
        Assert.Equal(parent.GetKey(), parent.GetQueueableId()); Assert.Equal("jobs", parent.GetQueueableConnection());
        Assert.Equal(new[] { "Child", "Child.Parent" }, parent.GetQueueableRelations());
        Assert.Equal(new[] { "Child", "Child.Parent" }, parent.GetQueueableRelations());
    }
    [Fact]
    public void CollectionPreservesIdsAndIntersectsRelationsWhileRejectingMixedIdentity()
    {
        var first = new Record { ConnectionName = "jobs" }; first.SetAttribute("id", 2);
        var second = new Record { ConnectionName = "jobs" }; second.SetAttribute("id", 1);
        first.SetRelation("Child", null); first.SetRelation("Parent", null); second.SetRelation("Parent", null);
        var models = new ModelCollection([first, second, first]);
        Assert.Equal(typeof(Record), models.GetQueueableClass());
        Assert.Equal(new[] { first.GetKey(), second.GetKey(), first.GetKey() }, models.GetQueueableIds());
        Assert.Equal(new[] { "Parent" }, models.GetQueueableRelations()); Assert.Equal("jobs", models.GetQueueableConnection());
        second.ConnectionName = "other"; Assert.Throws<InvalidOperationException>(() => models.GetQueueableConnection());
        models.Add(new OtherRecord()); Assert.Throws<InvalidOperationException>(() => models.GetQueueableClass());
        var empty = new ModelCollection(); Assert.Null(empty.GetQueueableClass()); Assert.Null(empty.GetQueueableConnection()); Assert.Empty(empty.GetQueueableIds()); Assert.Empty(empty.GetQueueableRelations());
    }
    [Fact]
    public void PropertyConversionCapturesOnlyIdentityAndHonorsRelationSuppression()
    {
        var serializer = new ModelIdentifierSerializer(); var model = new Record { ConnectionName = "jobs" };
        model.SetAttribute("id", 7); model.SetAttribute("secret", "not-identity"); model.SetRelation("Child", null);
        var identifier = Assert.IsType<ModelIdentifier>(serializer.Serialize(model));
        Assert.Equal(typeof(Record), identifier.Class); Assert.Equal(model.GetKey(), identifier.Id);
        Assert.Equal("jobs", identifier.Connection); Assert.Equal(new[] { "Child" }, identifier.Relations);
        Assert.Empty(Assert.IsType<ModelIdentifier>(serializer.Serialize(model, false)).Relations);
        var values = new ModelCollection([model]);
        var collection = Assert.IsType<ModelIdentifier>(serializer.Serialize(values));
        Assert.Null(collection.CollectionClass); Assert.Equal(new[] { model.GetKey() }, Assert.IsType<object[]>(collection.Id));
        Assert.Equal(typeof(CustomModels), Assert.IsType<ModelIdentifier>(serializer.Serialize(new CustomModels { model })).CollectionClass);
        var ordinary = new object[] { model }; Assert.Same(ordinary, serializer.Serialize(ordinary));
        Assert.Null(serializer.Serialize(null));
    }
    [Fact]
    public void NativeIdentifierShapesAndMixedCollectionErrorsMatch()
    {
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var first = new Record { ConnectionName = "jobs" }; first.SetAttribute("id", 2);
            var second = new Record { ConnectionName = "jobs" }; second.SetAttribute("id", 1);
            first.SetRelation("Child", null); first.SetRelation("Parent", null); first.SetRelation("synthetic", null); second.SetRelation("Parent", null);
            var kind = row.GetProperty("kind").GetString();
            if (kind == "original" || kind!.StartsWith("restore-", StringComparison.Ordinal)) continue; // Replayed by QueuedModelRestorationTests.
            var serializer = new ModelIdentifierSerializer();
            if (kind is "types" or "connections")
            {
                Model other = kind == "types" ? new OtherRecord() : new Record { ConnectionName = "other" };
                var error = Assert.Throws<InvalidOperationException>(() => serializer.Serialize(new ModelCollection([first, other])));
                Assert.Equal(row.GetProperty("error").GetString(), error.Message); continue;
            }
            object value = kind switch { "collection" => new ModelCollection([first, second, first]), "custom" => new CustomModels { first }, "empty" => new ModelCollection(), _ => first };
            var result = Assert.IsType<ModelIdentifier>(serializer.Serialize(value, row.GetProperty("withRelations").GetBoolean()));
            var shape = new { @class = result.Class?.Name, id = result.Id, relations = result.Relations, connection = result.Connection, collectionClass = result.CollectionClass?.Name };
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("output").GetRawText()), System.Text.Json.JsonSerializer.SerializeToNode(shape)));
        }
    }
    private sealed class CustomModels : ModelCollection { }
    private sealed class OtherRecord : Model { }
    private sealed class Record : Model
    {
        public void Child() { }
        public void Parent() { }
    }
}
