using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public class QueuedModelVisibilityTests
{
    [Fact]
    public void OriginalInheritedPropertyLayoutExcludesParentPrivateModel()
    {
        var user = new User { ConnectionName = "testing" }; user.SetAttribute("id", 1);
        var command = new Child(user); var converter = new ModelIdentifierSerializer();
        var properties = converter.SerializeProperties(command);
        var shaped = properties.Where(pair => pair.Value is ModelIdentifier).ToDictionary(pair => pair.Key, pair =>
        {
            var identifier = (ModelIdentifier)pair.Value!;
            return new { @class = "ModelSerializationTestUser", id = identifier.Id, relations = identifier.Relations, connection = identifier.Connection, collectionClass = (string?)null };
        });
        Assert.Equal(2, shaped.Count); Assert.DoesNotContain(shaped.Keys, key => key.Contains("user3", StringComparison.Ordinal));
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        var row = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.TryGetProperty("source", out var source) && source.GetString() == "test_model_serialization_structure");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(new object[] { new object[] { "serialized", shaped } })));
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE users(id INTEGER PRIMARY KEY); INSERT INTO users VALUES(1)"; setup.ExecuteNonQuery(); }
        var restored = Assert.IsType<Child>(new QueueCommandSerializer(new ModelIdentifierRestorer(_ => db)).Capture(command).Restore());
        Assert.NotNull(restored.user); Assert.NotNull(restored.Second()); Assert.Null(restored.Third());
    }
    [Fact]
    public void InheritedAutoPropertiesKeepTheirDeclaredVisibilityAndLeafPrivateModelsRemainSerializable()
    {
        var user = new User(); user.SetAttribute("id", 1);
        var value = new AutoChild(user); var properties = new ModelIdentifierSerializer().SerializeProperties(value);
        Assert.IsType<ModelIdentifier>(properties["PublicUser"]);
        Assert.IsType<ModelIdentifier>(properties["\0*\0ProtectedUser"]);
        Assert.IsType<ModelIdentifier>(properties["\0" + typeof(AutoChild).FullName + "\0leafUser"]);
        Assert.DoesNotContain(properties.Keys, key => key.Contains("PrivateUser", StringComparison.Ordinal));
    }
    private class AutoParent(User user) : Queueable
    {
        public User PublicUser { get; } = user;
        protected User ProtectedUser { get; } = user;
        private User PrivateUser { get; } = user;
    }
    private sealed class AutoChild(User user) : AutoParent(user) { private readonly User leafUser = user; public User Leaf() => leafUser; }
    public sealed class User : Model { public override string Table => "users"; }
    private class Parent(User value) : Queueable
    {
        public User user = value;
        protected User user2 = value;
        private User? user3 = value;
        public User Second() => user2;
        public User? Third() => user3;
    }
    private sealed class Child(User user) : Parent(user) { }
}
