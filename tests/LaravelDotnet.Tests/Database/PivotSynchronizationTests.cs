using System.Text.Json;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// Integration/Database/EloquentBelongsToManyTest::testSyncMethod, testSyncMethodWithModels,
// testSyncWithoutDetachingMethod, testSyncMethodWithEmptyValueDoesNotQueryWhenDetachingDisabled,
// and testToggleMethod.
public sealed class PivotSynchronizationTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed class Role : Model { public override bool Timestamps => false; }

    [Fact]
    public void SyncsTheRequestedSetAndReportsAttachedDetachedAndUpdatedIds()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var other = Model.Find<User>(db, 2)!;
        other.BelongsToMany<Role>(db).Attach(2);
        var relation = user.BelongsToMany<Role>(db);
        Assert.Equal(new object?[] { 1L, 2L }, relation.Sync(new[] { 1, 2 }).Attached);
        var changes = relation.Sync(new[] { 1, 3, 4 });
        Assert.Equal(new object?[] { 3L, 4L }, changes.Attached);
        Assert.Equal(new object?[] { 2L }, changes.Detached);
        Assert.Empty(changes.Updated);
        Assert.Equal(new object?[] { 1L, 3L, 4L }, relation.OrderBy("roles.id").Get().Select(role => role.GetKey()));
        Assert.Equal(2L, Assert.Single(other.BelongsToMany<Role>(db).Get()).GetKey());
        Assert.Equal("{\"attached\":[3,4],\"detached\":[2],\"updated\":[]}", JsonSerializer.Serialize(changes));
        var removed = relation.Sync(Array.Empty<int>());
        Assert.Equal(3, removed.Detached.Count);
        Assert.Empty(relation.Get());
        Assert.Equal(4, Model.Query<Role>(db).Count());
    }

    [Fact]
    public void AcceptsModelsAndNormalizesNumericIdsWithoutDuplicatingLinks()
    {
        using var db = OpenDatabase();
        var relation = Model.Find<User>(db, 1)!.BelongsToMany<Role>(db);
        relation.Sync(Model.Query<Role>(db).Where("id", "<=", 2).Get());
        var unchanged = relation.Sync(new[] { "1", "2", "2" });
        Assert.Empty(unchanged.Attached);
        Assert.Empty(unchanged.Detached);
        Assert.Empty(unchanged.Updated);
        Assert.Equal(2, relation.Count());
    }

    [Fact]
    public void UpdatesPerRecordAttributesAndDeduplicatesDesiredIds()
    {
        using var db = OpenDatabase();
        var relation = Model.Find<User>(db, 1)!.BelongsToMany<Role>(db).WithPivot("flag");
        relation.Attach(1);
        var changes = relation.SyncRecords([
            new(1, new Dictionary<string, object?> { ["flag"] = "earlier" }),
            new(1L, new Dictionary<string, object?> { ["flag"] = "latest" }),
            new(2, new Dictionary<string, object?> { ["flag"] = "new" })
        ]);
        Assert.Equal(new object?[] { 2L }, changes.Attached);
        Assert.Equal(new object?[] { 1L }, changes.Updated);
        Assert.Empty(changes.Detached);
        var roles = relation.OrderBy("roles.id").Get();
        Assert.Equal("latest", Assert.IsType<Pivot>(roles[0].GetRelation("pivot"))["flag"]);
        Assert.Equal("new", Assert.IsType<Pivot>(roles[1].GetRelation("pivot"))["flag"]);
    }

    [Fact]
    public void PreservesExistingLinksWithoutDetachingAndAppliesSharedValues()
    {
        using var db = OpenDatabase();
        var relation = Model.Find<User>(db, 1)!.BelongsToMany<Role>(db).WithPivot("flag");
        relation.Sync(new[] { 1 });
        var added = relation.SyncWithoutDetaching(new[] { 2 });
        Assert.Equal(new object?[] { 2L }, added.Attached);
        Assert.Empty(added.Detached);
        Assert.Equal(2, relation.Count());
        var changed = relation.SyncWithPivotValues(new[] { 1, 2, 3 },
            new Dictionary<string, object?> { ["flag"] = "shared" });
        Assert.Equal(new object?[] { 3L }, changed.Attached);
        Assert.Equal(new object?[] { 1L, 2L }, changed.Updated);
        Assert.All(relation.Get(), role => Assert.Equal("shared", Assert.IsType<Pivot>(role.GetRelation("pivot"))["flag"]));
    }

    [Fact]
    public void EmptySyncWithoutDetachingDoesNotAccessTheConnection()
    {
        using var closed = new SqliteConnection("Data Source=:memory:");
        var user = new User();
        user["id"] = 1;
        var relation = user.BelongsToMany<Role>(closed);
        var changes = relation.SyncWithoutDetaching(Array.Empty<int>());
        Assert.Empty(changes.Attached);
        Assert.Empty(changes.Detached);
        Assert.Empty(changes.Updated);
        Assert.Empty(relation.SyncRecords([], detaching: false).Attached);
    }

    [Fact]
    public void TogglesOnlyRequestedIdsAndSupportsPivotAttributes()
    {
        using var db = OpenDatabase();
        var relation = Model.Find<User>(db, 1)!.BelongsToMany<Role>(db).WithPivot("flag");
        relation.AttachMany(new[] { 1, 2 });
        var changes = relation.Toggle(new[] { 2, 3 });
        Assert.Equal(new object?[] { 3L }, changes.Attached);
        Assert.Equal(new object?[] { 2L }, changes.Detached);
        Assert.Equal("{\"attached\":[3],\"detached\":[2]}", JsonSerializer.Serialize(changes));
        var more = relation.ToggleRecords([new(3), new(4, new Dictionary<string, object?> { ["flag"] = "new" })]);
        Assert.Equal(new object?[] { 4L }, more.Attached);
        Assert.Equal(new object?[] { 3L }, more.Detached);
        var roles = relation.OrderBy("roles.id").Get();
        Assert.Equal(new object?[] { 1L, 4L }, roles.Select(role => role.GetKey()));
        Assert.Equal("new", Assert.IsType<Pivot>(roles[1].GetRelation("pivot"))["flag"]);
    }

    [Fact]
    public void SyncRespectsPivotScopesWithoutRemovingOtherLinks()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        user.BelongsToMany<Role>(db).Attach(1, new Dictionary<string, object?> { ["flag"] = "selected" });
        user.BelongsToMany<Role>(db).Attach(2, new Dictionary<string, object?> { ["flag"] = "keep" });
        var selected = user.BelongsToMany<Role>(db).WherePivot("flag", "selected");
        var changes = selected.SyncRecords([new(3, new Dictionary<string, object?> { ["flag"] = "selected" })]);
        Assert.Equal(new object?[] { 1L }, changes.Detached);
        Assert.Equal(new object?[] { 3L }, changes.Attached);
        Assert.Equal(new object?[] { 2L, 3L }, user.BelongsToMany<Role>(db).OrderBy("roles.id").Get().Select(role => role.GetKey()));
    }

    [Fact]
    public void RetainsCustomStringKeysInChangeReports()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var relation = user.BelongsToMany<Role>(db, "memberships", "user_code", "role_code", "code", "code");
        Assert.Equal(new object?[] { "r1", "r2" }, relation.Sync(new[] { "r1", "r2" }).Attached);
        var changes = relation.Sync(new[] { "r2", "r3" });
        Assert.Equal(new object?[] { "r3" }, changes.Attached);
        Assert.Equal(new object?[] { "r1" }, changes.Detached);
        Assert.Equal(2, relation.Count());
    }

    [Fact]
    public void CallerTransactionRollsBackDetachAndAttachWhenSyncFails()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        user.BelongsToMany<Role>(db).Attach(1);
        using (var transaction = db.BeginTransaction())
        {
            var relation = user.BelongsToMany<Role>(db, transaction: transaction);
            Assert.Throws<SqliteException>(() => relation.Sync(new[] { 2, 999 }));
            transaction.Rollback();
        }
        Assert.Equal(1L, Assert.Single(user.BelongsToMany<Role>(db).Get()).GetKey());
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE roles (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE role_user (user_id INTEGER REFERENCES users(id), role_id INTEGER REFERENCES roles(id), flag TEXT, UNIQUE(user_id,role_id)); " +
            "CREATE TABLE memberships (user_code TEXT, role_code TEXT); " +
            "INSERT INTO users VALUES (1,'u1'),(2,'u2'); " +
            "INSERT INTO roles VALUES (1,'r1'),(2,'r2'),(3,'r3'),(4,'r4')";
        command.ExecuteNonQuery();
        return db;
    }
}
