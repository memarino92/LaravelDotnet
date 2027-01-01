using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public class QueuedPivotIdentifierTests
{
    private const string MorphName = "Illuminate\\Tests\\Integration\\Database\\PivotSerializationTestProject";
    [Fact]
    public void OriginalPivotSerializationAssertionsReplay()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-pivot-identifiers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var source = row.GetProperty("source").GetString()!;
            if (source is "identity-values" or "collection-order") continue; // Replayed by native edge observation tests.
            var morph = source.Contains("Morph", StringComparison.Ordinal); var multiple = source.Contains("Collection", StringComparison.Ordinal);
            using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
            using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE project_users(user_id INTEGER,project_id INTEGER); CREATE TABLE taggables(tag_id INTEGER,taggable_id INTEGER,taggable_type TEXT)"; setup.ExecuteNonQuery(); }
            var pivots = new ModelCollection();
            for (var id = 1; id <= (multiple ? 2 : 1); id++)
            {
                var values = morph ? new Dictionary<string, object?> { ["tag_id"] = id, ["taggable_id"] = 1, ["taggable_type"] = MorphName } : new Dictionary<string, object?> { ["user_id"] = id, ["project_id"] = 1 };
                Pivot pivot = morph ? Model.Hydrate<Attachment>(values) : Model.Hydrate<Collaborator>(values); pivots.Add(pivot);
                using var insert = db.CreateCommand(); insert.CommandText = morph ? "INSERT INTO taggables VALUES($id,1,$type)" : "INSERT INTO project_users VALUES($id,1)"; insert.Parameters.AddWithValue("$id", id); if (morph) insert.Parameters.AddWithValue("$type", MorphName); insert.ExecuteNonQuery();
            }
            var serializer = new QueueCommandSerializer(new ModelIdentifierRestorer(_ => db));
            var restored = multiple ? Assert.IsType<CollectionCommand>(serializer.Capture(new CollectionCommand { Pivots = pivots }).Restore()).Pivots : new ModelCollection([Assert.IsType<Command>(serializer.Capture(new Command { Pivot = (Pivot)pivots[0] }).Restore()).Pivot]);
            var assertions = new List<object[]>();
            if (morph) foreach (var pivot in restored) { assertions.Add(["equals", pivot.GetAttribute("tag_id")!]); assertions.Add(["equals", pivot.GetAttribute("taggable_id")!]); assertions.Add(["equals", pivot.GetAttribute("taggable_type")!]); }
            else { assertions.Add(["equals", restored[0].GetAttribute("user_id")!]); assertions.Add(["equals", restored[multiple ? 1 : 0].GetAttribute("project_id")!]); }
            if (!multiple) Assert.True(restored[0].Save(db));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
        }
    }
    [Fact]
    public void PivotIdsPreferPrimaryKeysAndCompositeCollectionRestorationUsesDatabaseOrder()
    {
        var pivot = new Collaborator(); pivot.SetAttribute("project_id", 1); pivot.SetAttribute("user_id", 2);
        Assert.Equal("project_id:1:user_id:2", pivot.GetQueueableId()); pivot.SetAttribute("id", 0); Assert.Equal(pivot.GetKey(), pivot.GetQueueableId());
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE project_users(user_id INTEGER,project_id INTEGER); INSERT INTO project_users VALUES(1,1),(2,1)"; setup.ExecuteNonQuery(); }
        var identifier = new ModelIdentifier(typeof(Collaborator), new object?[] { "project_id:1:user_id:2", "project_id:1:user_id:99", "project_id:1:user_id:1", "project_id:1:user_id:2" }, [], "write");
        var restored = Assert.IsType<ModelCollection>(new ModelIdentifierRestorer(_ => db).Restore(identifier));
        Assert.Equal(new object?[] { 1L, 2L }, restored.Select(model => model.GetAttribute("user_id"))); Assert.All(restored, model => Assert.Equal("write", model.ConnectionName));
    }
    [Fact]
    public void MorphCompositeQueryDoesNotRestoreAnotherMorphDiscriminator()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE taggables(tag_id INTEGER,taggable_id INTEGER,taggable_type TEXT); INSERT INTO taggables VALUES(1,1,'other')"; setup.ExecuteNonQuery(); }
        var pivot = new Attachment(); pivot.SetAttribute("tag_id", 1); pivot.SetAttribute("taggable_id", 1);
        Assert.Throws<ModelNotFoundException>(() => new ModelIdentifierRestorer(_ => db).Restore(new ModelIdentifierSerializer().Serialize(pivot)));
    }
    [Fact]
    public void NativePivotIdentityAndOrderingObservationsMatch()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-pivot-identifiers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var source = row.GetProperty("source").GetString();
            if (source == "identity-values")
            {
                var morph = row.GetProperty("morph").GetBoolean(); Pivot pivot = morph ? new MorphPivot().SetMorphType("kind").SetMorphClass("project") : new Pivot();
                pivot.SetPivotKeys("project_id", "user_id"); pivot.SetAttribute("project_id", 1); pivot.SetAttribute("user_id", 2);
                var primary = row.GetProperty("primary"); if (primary.ValueKind != JsonValueKind.Null) pivot.SetAttribute("id", primary.ValueKind == JsonValueKind.String ? primary.GetString() : primary.GetInt32());
                Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("identity").GetRawText()), JsonSerializer.SerializeToNode(pivot.GetQueueableId())));
            }
            else if (source == "collection-order")
            {
                using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
                using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE project_users(user_id INTEGER,project_id INTEGER); INSERT INTO project_users VALUES(1,1),(2,1)"; setup.ExecuteNonQuery(); }
                var restored = Assert.IsType<ModelCollection>(new ModelIdentifierRestorer(_ => db).Restore(new ModelIdentifier(typeof(Collaborator), new object?[] { "project_id:1:user_id:2", "project_id:1:user_id:99", "project_id:1:user_id:1", "project_id:1:user_id:2" }, [], null)));
                Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("userIds").GetRawText()), JsonSerializer.SerializeToNode(restored.Select(model => model.GetAttribute("user_id")))));
            }
        }
    }
    private sealed class Command : Queueable { public Pivot Pivot { get; set; } = null!; }
    private sealed class CollectionCommand : Queueable { public ModelCollection Pivots { get; set; } = new(); }
    public sealed class Collaborator : Pivot { public Collaborator() { SetPivotKeys("project_id", "user_id"); } public override string Table => "project_users"; }
    public sealed class Attachment : MorphPivot { public Attachment() { SetPivotKeys("taggable_id", "tag_id"); MorphType = "taggable_type"; MorphDiscriminator = MorphName; } public override string Table => "taggables"; }
}
