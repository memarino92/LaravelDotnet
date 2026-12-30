using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentHasOneTest::testRelationIsProperlyInitialized and testModelsAreProperlyMatchedToParents.
public sealed class HasOneRelationshipTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed class Profile : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["name", "active"];
    }

    [Fact]
    public void RetrievesOneChildAndCachesTheInverseParent()
    {
        using var db = OpenDatabase();
        Seed(db, "INSERT INTO profiles (id,user_id,name) VALUES (1,1,'First'),(2,1,'Second'),(3,NULL,'Orphan')");
        var user = Model.Find<User>(db, 1)!;
        var relation = user.HasOne<Profile>(db).Inverse("user");
        Assert.Equal("user_id", relation.ForeignKeyName);
        Assert.Equal("id", relation.LocalKeyName);
        Assert.Same(user, relation.Parent);
        var profile = relation.GetResults()!;
        Assert.Equal("First", profile["name"]);
        Assert.Same(user, profile.GetRelation("user"));
        Assert.Null(Model.Find<User>(db, 2)!.HasOne<Profile>(db).GetResults());
        Assert.Null(new User().HasOne<Profile>(db).GetResults());
    }

    [Fact]
    public void DoesNotQueryForAnUnsavedParentWithNoKey()
    {
        using var closed = new SqliteConnection("Data Source=:memory:");
        Assert.Null(new User().HasOne<Profile>(closed).GetResults());
    }

    [Fact]
    public void EagerLoadsTheFirstMatchAndInitializesMissingRelationsToNull()
    {
        using var db = OpenDatabase();
        Seed(db, "INSERT INTO profiles (id,user_id,name) VALUES (1,1,'First'),(2,1,'Second'),(3,2,'Other'),(4,NULL,'Orphan')");
        var users = Model.Query<User>(db).OrderBy("id").WithHasOne<Profile>("profile").Get();
        Assert.Equal(3, users.Count);
        Assert.All(users, user => Assert.True(user.RelationLoaded("profile")));
        Assert.Equal("First", Assert.IsType<Profile>(users[0].GetRelation("profile"))["name"]);
        Assert.Equal("Other", Assert.IsType<Profile>(users[1].GetRelation("profile"))["name"]);
        Assert.Null(users[2].GetRelation("profile"));
        Assert.Contains("\"profile\":null", users[2].ToJson());
    }

    [Fact]
    public void AppliesCustomKeysAndRelatedQueryConstraints()
    {
        using var db = OpenDatabase();
        Seed(db, "INSERT INTO profiles (id,owner_code,name,active) VALUES " +
            "(1,'a','Inactive',0),(2,'a','Earlier',1),(3,'a','Latest',1),(4,'b','Other inactive',0)");
        var users = Model.Query<User>(db).OrderBy("id")
            .WithHasOne<Profile>("primaryProfile", "owner_code", "code",
                query => query.Where("active", 1).OrderBy("id", "desc")).Get();
        Assert.Equal("Latest", Assert.IsType<Profile>(users[0].GetRelation("primaryProfile"))["name"]);
        Assert.Null(users[1].GetRelation("primaryProfile"));
        Assert.Null(users[2].GetRelation("primaryProfile"));
        var direct = users[0].HasOne<Profile>(db, "owner_code", "code");
        direct.Where("active", 1).OrderBy("id", "desc");
        Assert.Equal("Latest", direct.GetResults()!["name"]);
    }

    [Fact]
    public void CreatesAndSavesChildrenWithParentKeysAndInverseRelations()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var relation = user.HasOne<Profile>(db).Inverse("user");
        var profile = relation.Create(new Dictionary<string, object?> { ["name"] = "Taylor", ["user_id"] = 99 });
        Assert.Equal(user.GetKey(), profile["user_id"]);
        Assert.Same(user, profile.GetRelation("user"));
        Assert.Equal(profile.GetKey(), user.HasOne<Profile>(db).GetResults()!.GetKey());
        var otherUser = Model.Find<User>(db, 2)!;
        Assert.Same(profile, otherUser.HasOne<Profile>(db).Save(profile));
        Assert.Null(user.HasOne<Profile>(db).GetResults());
        Assert.Equal(profile.GetKey(), otherUser.HasOne<Profile>(db).GetResults()!.GetKey());
    }

    [Fact]
    public void HonorsSoftDeleteScopesInDirectAndEagerQueries()
    {
        using var db = OpenDatabase();
        Seed(db, "INSERT INTO profiles (id,user_id,name,deleted_at) VALUES (1,1,'Deleted','2026-01-01 00:00:00')");
        var user = Model.Find<User>(db, 1)!;
        Assert.Null(user.HasOne<Profile>(db).GetResults());
        Assert.Equal("Deleted", user.HasOne<Profile>(db).WithTrashed().First()!["name"]);
        Assert.Null(Model.Query<User>(db).WithHasOne<Profile>("profile").Find(1)!.GetRelation("profile"));
        var loaded = Model.Query<User>(db).WithHasOne<Profile>("profile", configure: query => query.WithTrashed()).Find(1)!;
        Assert.Equal("Deleted", Assert.IsType<Profile>(loaded.GetRelation("profile"))["name"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        Seed(db, "CREATE TABLE users (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE profiles (id INTEGER PRIMARY KEY, user_id INTEGER, owner_code TEXT, name TEXT, active INTEGER, deleted_at TEXT); " +
            "INSERT INTO users VALUES (1,'a'),(2,'b'),(3,'c')");
        return db;
    }

    private static void Seed(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
