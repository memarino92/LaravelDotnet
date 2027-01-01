using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public class QueuedModelSuppressionReferenceTests
{
    [Fact]
    public void OriginalRelationSuppressionAssertionsReplay()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (!row.TryGetProperty("source", out var method) || !method.GetString()!.StartsWith("test_it_respects_without_relations", StringComparison.Ordinal)) continue;
            using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
            using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE users(id INTEGER PRIMARY KEY,email TEXT); INSERT INTO users VALUES(1,'taylor@laravel.com')"; setup.ExecuteNonQuery(); }
            var user = new User { ConnectionName = "testing" }; user.SetAttribute("id", 1); user.SetRelation("roles", new ModelCollection());
            Assert.Equal(new[] { "roles" }, user.GetQueueableRelations());
            var source = method.GetString(); var property = source == "test_it_respects_without_relations_attribute";
            object command = property ? new PropertyCommand { User = user } : source!.EndsWith("_parent_class", StringComparison.Ordinal) ? new InheritedCommand { User = user } : new ClassCommand { User = user };
            var snapshot = new QueueCommandSerializer(new ModelIdentifierRestorer(_ => db)).Capture(command);
            var restored = snapshot.Restore(); var model = (User)restored.GetType().GetProperty("User")!.GetValue(restored)!;
            Assert.False(model.RelationLoaded("roles")); Assert.Equal("taylor@laravel.com", model.GetAttribute("email"));
            var assertions = new List<object[]>();
            if (!source!.EndsWith("_parent_class", StringComparison.Ordinal))
            {
                var identifier = Assert.IsType<ModelIdentifier>(new ModelIdentifierSerializer().Serialize(model));
                var shape = new { @class = "User", id = identifier.Id, relations = identifier.Relations, connection = identifier.Connection, collectionClass = (string?)null };
                object state = property ? new { user = shape } : new { user = shape, value = new { value = "hello" } };
                assertions.Add(["serialized", state]);
            }
            if (!property)
            {
                assertions.Add(["false", model.RelationLoaded("roles")]);
                assertions.Add(["same", Assert.IsAssignableFrom<ClassCommand>(restored).Value.Value]);
            }
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
        }
    }
    public sealed class User : Model { public override string Table => "users"; public void roles() { } }
    private sealed class PropertyCommand : Queueable { [WithoutRelations] public User User { get; set; } = null!; }
    [WithoutRelations] private class ClassCommand : Queueable { public User User { get; set; } = null!; public ValueObject Value { get; set; } = new(); }
    private sealed class InheritedCommand : ClassCommand { }
    private sealed class ValueObject { public string Value { get; set; } = "hello"; }
}
