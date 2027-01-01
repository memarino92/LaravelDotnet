using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public class QueuedModelConnectionReferenceTests
{
    [Fact]
    public void OriginalConnectionAssertionsReplayAgainstSeparateDatabases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (!row.TryGetProperty("source", out var method) || method.GetString() is not ("testItSerializeUserOnDefaultConnection" or "testItSerializeUserOnDifferentConnection" or "testItFailsIfModelsOnMultiConnections")) continue;
            var source = method.GetString(); var selected = source == "testItSerializeUserOnDifferentConnection" ? "custom" : "write";
            using var wanted = Open("mohamed@laravel.com", "taylor@laravel.com"); using var other = Open("wrong-first", "wrong-second");
            var trace = new List<string?>(); var restorer = new ModelIdentifierRestorer(name => { trace.Add(name); return name == selected ? wanted : other; });
            var users = new ModelQuery<User>(wanted).Get(); foreach (var user in users) user.ConnectionName = selected;
            var assertions = new List<object[]>(); var serializer = new QueueCommandSerializer(restorer);
            if (source == "testItFailsIfModelsOnMultiConnections")
            {
                users[0].ConnectionName = "custom"; users[1].ConnectionName = "write";
                var failure = Assert.Throws<InvalidOperationException>(() => serializer.Capture(new CollectionCommand { Users = new ModelCollection(users) }));
                assertions.Add(["exception", failure.Message]); Assert.Empty(trace);
            }
            else
            {
                var restored = Assert.IsType<UserCommand>(serializer.Capture(new UserCommand { User = users[0] }).Restore());
                assertions.Add(["same", restored.User.ConnectionName!]); assertions.Add(["same", restored.User.GetAttribute("email")!]);
                var collection = Assert.IsType<CollectionCommand>(serializer.Capture(new CollectionCommand { Users = new ModelCollection(users) }).Restore());
                foreach (var user in collection.Users) { assertions.Add(["same", user.ConnectionName!]); assertions.Add(["same", user.GetAttribute("email")!]); }
                Assert.Equal(2, trace.Count); Assert.All(trace, name => Assert.Equal(selected, name));
            }
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
        }
    }
    private static SqliteConnection Open(string first, string second)
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users(id INTEGER PRIMARY KEY,email TEXT); INSERT INTO users VALUES(1,$first),(2,$second)";
        command.Parameters.AddWithValue("$first", first); command.Parameters.AddWithValue("$second", second); command.ExecuteNonQuery(); return db;
    }
    public sealed class User : Model { public override string Table => "users"; }
    private sealed class UserCommand : Queueable { public User User { get; set; } = null!; }
    private sealed class CollectionCommand : Queueable { public ModelCollection Users { get; set; } = new(); }
}
