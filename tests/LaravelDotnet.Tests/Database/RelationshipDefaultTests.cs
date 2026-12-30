using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentBelongsToTest::testBelongsToWithDefault, testBelongsToWithDynamicDefault,
// testBelongsToWithArrayDefault; SupportsDefaultModels and relation init/match contracts.
public sealed class RelationshipDefaultTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed class Post : Model { public override bool Timestamps => false; }
    private sealed class Profile : Model { public override bool Timestamps => false; }

    [Fact]
    public void ReturnsAnUnsavedEmptyDefaultWithoutQueryingForANullForeignKey()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var post = new Post();
        var relation = post.BelongsTo<User>(db).WithDefault();
        var user = relation.GetResults()!;
        Assert.False(user.Exists);
        Assert.Empty(user.GetAttributes());
        Assert.NotSame(user, relation.GetResults());
        Assert.Null(post["user_id"]);
        Assert.False(post.RelationLoaded("user"));
        Assert.Null(relation.WithDefault(false).GetResults());
    }

    [Fact]
    public void ForceFillsDefaultsAndPassesTheParentToDynamicCallbacks()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var post = new Post();
        post["title"] = "Draft";
        var user = post.BelongsTo<User>(db).WithDefault(new Dictionary<string, object?> { ["username"] = "taylor" }).GetResults()!;
        Assert.Equal("taylor", user["username"]);
        Assert.False(user.Exists);
        var dynamic = post.BelongsTo<User>(db).WithDefault((owner, parent) =>
        {
            Assert.Same(post, parent);
            owner["username"] = parent["title"];
        }).GetResults()!;
        Assert.Equal("Draft", dynamic["username"]);
        Assert.Null(post["user_id"]);
    }

    [Fact]
    public void AllowsFactoriesToReplaceTheDefaultOrReturnNullToKeepIt()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var post = new Post();
        var replacement = new User();
        var relation = post.BelongsTo<User>(db).WithDefault(ModelDefault<User>.Factory((_, _) => replacement));
        Assert.Same(replacement, relation.GetResults());
        relation.WithDefault(ModelDefault<User>.Factory((model, _) => { model["username"] = "guest"; return null; }));
        Assert.Equal("guest", relation.GetResults()!["username"]);
    }

    [Fact]
    public void InitializesHasOneDefaultKeysAndInverseBeforeTheCallback()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 2)!;
        var relation = user.HasOne<Profile>(db, "owner_code", "code").Inverse("user")
            .WithDefault((profile, parent) =>
            {
                Assert.Equal("b", profile["owner_code"]);
                Assert.Same(user, profile.GetRelation("user"));
                Assert.Same(user, parent);
                profile["name"] = "Guest";
            });
        var result = relation.GetResults()!;
        Assert.Equal("Guest", result["name"]);
        Assert.False(result.Exists);
        Assert.Equal(1, Model.Query<Profile>(db).Count());
        Assert.True(relation.Save(result)!.Exists);
        Assert.Equal("b", Model.Find<Profile>(db, result.GetKey()!)!["owner_code"]);
    }

    [Fact]
    public void SkipsDefaultCallbacksWhenDirectRetrievalFindsARow()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var profile = user.HasOne<Profile>(db).WithDefault((_, _) => throw new InvalidOperationException()).GetResults()!;
        Assert.True(profile.Exists);
        Assert.Equal("Actual", profile["name"]);
        var post = Model.Find<Post>(db, 3)!;
        Assert.True(post.BelongsTo<User>(db).WithDefault((_, _) => throw new InvalidOperationException()).GetResults()!.Exists);
        post["user_id"] = 99;
        Assert.Equal("Guest", post.BelongsTo<User>(db)
            .WithDefault(new Dictionary<string, object?> { ["name"] = "Guest" }).GetResults()!["name"]);
    }

    [Fact]
    public void EagerBelongsToInitializesDistinctDefaultsThenReplacesMatches()
    {
        using var db = OpenDatabase();
        var initialized = new List<User>();
        var defaults = ModelDefault<User>.Configure((owner, post) =>
        {
            owner["name"] = post["title"];
            initialized.Add(owner);
        });
        var posts = Model.Query<Post>(db).OrderBy("id").WithBelongsTo<User>("user", defaultModel: defaults).Get();
        Assert.Equal(3, initialized.Count);
        Assert.Same(initialized[0], posts[0].GetRelation("user"));
        Assert.Same(initialized[1], posts[1].GetRelation("user"));
        Assert.NotSame(initialized[0], initialized[1]);
        Assert.False(initialized[0].Exists);
        Assert.Equal("Null key", initialized[0]["name"]);
        Assert.Equal("Missing owner", initialized[1]["name"]);
        var actual = Assert.IsType<User>(posts[2].GetRelation("user"));
        Assert.True(actual.Exists);
        Assert.NotSame(initialized[2], actual);
        Assert.Equal("Taylor", actual["name"]);
    }

    [Fact]
    public void EagerHasOneDefaultsReceiveCustomKeysAndRemainUnsaved()
    {
        using var db = OpenDatabase();
        var initialized = 0;
        var defaults = ModelDefault<Profile>.Configure((profile, user) =>
        {
            Assert.Equal(user["code"], profile["owner_code"]);
            profile["name"] = "Guest " + user["code"];
            initialized++;
        });
        var users = Model.Query<User>(db).OrderBy("id")
            .WithHasOne<Profile>("profile", "owner_code", "code", defaultModel: defaults).Get();
        Assert.Equal(2, initialized);
        Assert.Equal("Actual", Assert.IsType<Profile>(users[0].GetRelation("profile"))["name"]);
        var missing = Assert.IsType<Profile>(users[1].GetRelation("profile"));
        Assert.Equal("Guest b", missing["name"]);
        Assert.False(missing.Exists);
        Assert.Contains("Guest b", users[1].ToJson());
        Assert.Equal(1, Model.Query<Profile>(db).Count());
    }

    [Fact]
    public void HasOneDefaultsAlsoWorkForParentsWithoutKeys()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var user = new User();
        var profile = user.HasOne<Profile>(db).WithDefault().GetResults()!;
        Assert.True(profile.GetAttributes().ContainsKey("user_id"));
        Assert.Null(profile["user_id"]);
        Assert.False(profile.Exists);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, code TEXT, name TEXT); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, title TEXT); " +
            "CREATE TABLE profiles (id INTEGER PRIMARY KEY, user_id INTEGER, owner_code TEXT, name TEXT); " +
            "INSERT INTO users VALUES (1,'a','Taylor'),(2,'b','Other'); " +
            "INSERT INTO profiles VALUES (1,1,'a','Actual'); " +
            "INSERT INTO posts VALUES (1,NULL,'Null key'),(2,99,'Missing owner'),(3,1,'Found')";
        command.ExecuteNonQuery();
        return db;
    }
}
