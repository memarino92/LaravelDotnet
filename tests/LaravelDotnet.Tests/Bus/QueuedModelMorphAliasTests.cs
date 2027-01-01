using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Queue;
using Xunit;
using Microsoft.Data.Sqlite;

namespace LaravelDotnet.Tests.Bus;

public class QueuedModelMorphAliasTests
{
    [Fact]
    public void AliasesApplyToEntitiesAndCollectionsWithoutChangingUnconfiguredSerialization()
    {
        var map = new MorphMap().Register<Record>("record"); var model = new Record(); model.SetAttribute("id", 1);
        var converter = new ModelIdentifierSerializer(map);
        var identifier = Assert.IsType<ModelIdentifier>(converter.Serialize(model));
        Assert.Equal("record", identifier.MorphAlias); Assert.Equal(typeof(Record), identifier.GetClass(map));
        Assert.Equal("record", Assert.IsType<ModelIdentifier>(converter.Serialize(new ModelCollection([model]))).MorphAlias);
        Assert.Null(Assert.IsType<ModelIdentifier>(new ModelIdentifierSerializer().Serialize(model)).MorphAlias);
        Assert.Null(Assert.IsType<ModelIdentifier>(converter.Serialize(new ModelCollection())).MorphAlias);
        var replacementMap = new MorphMap().Register<Replacement>("record");
        Assert.Equal(typeof(Replacement), identifier.GetClass(replacementMap));
        Assert.Throws<InvalidOperationException>(() => identifier.GetClass(new MorphMap()));
    }
    [Fact]
    public void OriginalMorphMapAssertionsReplayAfterNativeByteValidation()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY,email TEXT); INSERT INTO users VALUES(1,'taylor@laravel.com')"; setup.ExecuteNonQuery(); }
        var map = new MorphMap().Register<Record>("user"); var converter = new ModelIdentifierSerializer(map); var restorer = new ModelIdentifierRestorer(_ => db, map);
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (!row.TryGetProperty("source", out var source) || !source.GetString()!.StartsWith("test_it_users_morphmap", StringComparison.Ordinal)) continue;
            var model = new Record { ConnectionName = "testing" }; model.SetAttribute("id", 1);
            var collection = source.GetString()!.EndsWith("_collection", StringComparison.Ordinal);
            var identifier = Assert.IsType<ModelIdentifier>(converter.Serialize(collection ? new ModelCollection([model]) : model, false));
            var shape = new { @class = identifier.MorphAlias, id = identifier.Id, relations = identifier.Relations, connection = identifier.Connection, collectionClass = (string?)null };
            object state = collection ? new { users = shape } : new { user = shape, value = new { value = "hello" } };
            var assertions = new List<object[]> { new object[] { "serialized", state } };
            var restored = restorer.Restore(identifier);
            if (collection) { Assert.IsType<ModelCollection>(restored); assertions.Add(["instance", "Collection"]); }
            var restoredModel = collection ? Assert.Single((ModelCollection)restored!) : Assert.IsType<Record>(restored);
            Assert.Equal(model.GetKey(), restoredModel.GetKey()); Assert.Equal(model.ConnectionName, restoredModel.ConnectionName); assertions.Add(["true", true]);
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("assertions").GetRawText()), System.Text.Json.JsonSerializer.SerializeToNode(assertions)));
        }
    }
    public sealed class Record : Model { public override string Table => "users"; }
    public sealed class Replacement : Model { }
}
