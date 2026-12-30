using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentBelongsToTest::testAssociateMethodSetsForeignKeyOnModel,
// testAssociateMethodSetsForeignKeyOnModelById and testDissociateMethodUnsetsForeignKeyOnModel.
public sealed class BelongsToAssociationTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed class Post : Model { public override bool Timestamps => false; }

    [Fact]
    public void AssociatesAnOwnerAndReturnsTheChildWithoutSaving()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var child = new Post();
        var owner = new User();
        owner["id"] = 1;
        var relation = child.BelongsTo<User>(db);
        Assert.Same(child, relation.Child);
        Assert.Equal("user_id", relation.ForeignKeyName);
        Assert.Equal("id", relation.OwnerKeyName);
        Assert.Equal("user", relation.RelationName);
        Assert.Same(child, relation.Associate(owner));
        Assert.Equal(1L, child["user_id"]);
        Assert.Same(owner, child.GetRelation("user"));
        Assert.False(child.Exists);
        Assert.True(child.IsDirty("user_id"));
    }

    [Fact]
    public void AssociatingAnIdAlwaysClearsTheCachedOwner()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var child = new Post();
        child["user_id"] = 1;
        child.SyncOriginal();
        child.SetRelation("user", new User());
        Assert.Same(child, child.BelongsTo<User>(db).Associate(1));
        Assert.Equal(1, child["user_id"]);
        Assert.False(child.RelationLoaded("user"));
        Assert.True(child.IsClean());
    }

    [Fact]
    public void DissociatingCachesNullAndAssociatingNullClearsTheCache()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var child = new Post();
        child["user_id"] = 5;
        var relation = child.BelongsTo<User>(db);
        Assert.Same(child, relation.Dissociate());
        Assert.Null(child["user_id"]);
        Assert.True(child.RelationLoaded("user"));
        Assert.Null(child.GetRelation("user"));
        relation.Associate(null);
        Assert.Null(child["user_id"]);
        Assert.False(child.RelationLoaded("user"));
    }

    [Fact]
    public void PersistsAssociationsWithCustomKeysAndResolvesTheOwner()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, author_code TEXT NULL); " +
            "INSERT INTO users VALUES (1, 'taylor'), (2, 'other'); INSERT INTO posts VALUES (1, NULL)";
        command.ExecuteNonQuery();
        var child = Model.Find<Post>(db, 1)!;
        var owner = Model.Find<User>(db, 1)!;
        var relation = child.BelongsTo<User>(db, "author_code", "code", relationName: "author");
        relation.Associate(owner);
        Assert.Equal("taylor", child["author_code"]);
        Assert.Same(owner, child.GetRelation("author"));
        Assert.Null(Model.Find<Post>(db, 1)!["author_code"]);
        Assert.True(child.Save(db));
        var reloaded = Model.Find<Post>(db, 1)!;
        Assert.Equal(owner.GetKey(), reloaded.BelongsTo<User>(db, "author_code", "code").First()!.GetKey());
        relation.Dissociate();
        Assert.True(child.Save(db));
        Assert.Null(Model.Find<Post>(db, 1)!.BelongsTo<User>(db, "author_code", "code").First());
    }
}
