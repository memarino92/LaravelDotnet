using System.Data.Common;
using System.Text.Json;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public class QueuedPivotRelationRegressionTests
{
    [Fact]
    public void OriginalNestedPivotRegressionRestoresWithoutCapturingPivotRelationPaths()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        var row = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.TryGetProperty("source", out var method) && method.GetString() == "testItCanUnserializeNestedRelationshipsWithoutPivot");
        Assert.Empty(row.GetProperty("assertions").EnumerateArray()); // Original regression succeeds by completing unserialization.
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE users(id INTEGER PRIMARY KEY,email TEXT); CREATE TABLE roles(id INTEGER PRIMARY KEY); CREATE TABLE role_user(user_id INTEGER,role_id INTEGER); INSERT INTO users VALUES(1,'taylor@laravel.com'); INSERT INTO roles VALUES(1),(2); INSERT INTO role_user VALUES(1,1),(1,2)"; setup.ExecuteNonQuery(); }
        var user = new ModelQuery<User>(db).FindOrFail(1);
        var roles = Assert.IsAssignableFrom<IEnumerable<Model>>(user.GetRelated("roles", db)).ToArray();
        foreach (var role in roles)
        {
            var pivot = Assert.IsType<Pivot>(role.GetRelation("pivot"));
            pivot.SetRelation("user", user); pivot.SetRelation("role", role);
        }
        Assert.Equal(new[] { "roles" }, user.GetQueueableRelations());
        var serializer = new QueueCommandSerializer(new ModelIdentifierRestorer(_ => db));
        var restored = Assert.IsType<Command>(serializer.Capture(new Command { User = user }).Restore());
        var restoredRoles = Assert.IsAssignableFrom<IEnumerable<Model>>(restored.User.GetRelation("roles")).ToArray();
        Assert.Equal(2, restoredRoles.Length); Assert.Equal("taylor@laravel.com", restored.User.GetAttribute("email"));
        Assert.All(restoredRoles, role => { var pivot = Assert.IsType<Pivot>(role.GetRelation("pivot")); Assert.False(pivot.RelationLoaded("user")); Assert.False(pivot.RelationLoaded("role")); });
    }
    private sealed class Command : Queueable { public User User { get; set; } = null!; }
    public sealed class User : Model
    {
        public override string Table => "users";
        protected override bool IsQueueableRelation(string name) => name == "roles";
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name == "roles" ? BelongsToMany<Role>(connection, "role_user", "user_id", "role_id") : base.BuildRelationship(name, connection, transaction);
    }
    public sealed class Role : Model { public override string Table => "roles"; }
}
