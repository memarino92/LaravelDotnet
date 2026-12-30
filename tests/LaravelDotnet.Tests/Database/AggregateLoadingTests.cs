using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// EloquentCollectionLoadCountTest: one-query loading, duplicate/deleted models and attribute preservation;
// EloquentModelLoadCountTest and EloquentModelLoadSumTest single/multiple aggregate contracts.
public sealed class AggregateLoadingTests
{
    private sealed class User : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class Comment : Model { public override bool Timestamps => false; }
    private sealed class Role : Model { public override bool Timestamps => false; }

    [Fact]
    public void LoadsCountsAndExistsWithoutOverwritingDirtyAttributesOrRelations()
    {
        using var inner = OpenDatabase();
        var users = Model.Query<User>(inner).OrderBy("id").WithHasMany<Post>("posts").Get();
        var posts = users[0].GetRelation("posts");
        users[0]["name"] = "Edited";
        users[0]["local_default"] = 200;
        using var db = new CountingDbConnection(inner);
        var query = Model.Query<User>(db).Where("name", "not present").Limit(1)
            .WithCount<Post>("posts").WithExists<Post>("posts").WithHasMany<Post>("unused");
        Assert.Same(users, query.LoadAggregates(users));
        Assert.Equal(1, db.ReaderCount);
        Assert.Equal(new object?[] { 2L, 1L, 0L }, users.Select(user => user["posts_count"]));
        Assert.Equal(new object?[] { true, true, false }, users.Select(user => user["posts_exists"]));
        Assert.Equal("Edited", users[0]["name"]);
        Assert.Equal("Alice", users[0].GetOriginal("name"));
        Assert.Equal(200, users[0]["local_default"]);
        Assert.True(users[0].IsDirty("name", "local_default"));
        Assert.True(users[0].IsClean("posts_count", "posts_exists"));
        Assert.Equal(2L, users[0].GetOriginal("posts_count"));
        Assert.Equal(true, users[0].GetOriginal("posts_exists"));
        Assert.Equal(1L, users[0].GetAttributes()["posts_exists"]);
        Assert.Same(posts, users[0].GetRelation("posts"));
        Assert.False(users[0].RelationLoaded("unused"));
    }

    [Fact]
    public void LoadsDuplicateKeysAndInstancesWithOneQuery()
    {
        using var inner = OpenDatabase();
        var first = Model.Find<User>(inner, 1)!;
        var copy = Model.Find<User>(inner, 1)!;
        copy["name"] = "Independent";
        IReadOnlyList<User> users = [first, Model.Find<User>(inner, 2)!, copy, first];
        using var db = new CountingDbConnection(inner);
        Model.Query<User>(db).WithCount<Post>("posts").LoadAggregates(users);
        Assert.Equal(1, db.ReaderCount);
        Assert.Equal(new object?[] { 2L, 1L, 2L, 2L }, users.Select(user => user["posts_count"]));
        Assert.Equal("Independent", copy["name"]);
        Assert.True(copy.IsDirty("name"));
    }

    [Fact]
    public void IncludesSoftDeletedParentsAndHonorsRelatedScopes()
    {
        using var inner = OpenDatabase();
        var user = Model.Find<User>(inner, 1)!;
        user.Delete(inner);
        using var db = new CountingDbConnection(inner);
        Assert.Same(user, user.LoadAggregates(db, query => query.WithCount<Post>("posts")
            .WithCount<Post>("allPosts", post => post.WithTrashed())));
        Assert.Equal(1, db.ReaderCount);
        Assert.True(user.Trashed());
        Assert.Equal(2L, user["posts_count"]);
        Assert.Equal(3L, user["all_posts_count"]);
        Assert.True(user.IsClean("posts_count", "all_posts_count"));
    }

    [Fact]
    public void LoadsNumericAggregatesAndMergesQueryTimeCasts()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).OrderBy("id").Get();
        Model.Query<User>(db).WithSum<Post>("posts", "score").WithAvg<Post>("posts", "score")
            .WithCasts(new Dictionary<string, string> { ["posts_sum_score"] = "decimal:2" }).LoadAggregates(users);
        Assert.Equal("21.00", users[0]["posts_sum_score"]);
        Assert.Equal("21.00", users[0].GetOriginal("posts_sum_score"));
        Assert.Equal(21L, users[0].GetAttributes()["posts_sum_score"]);
        Assert.Equal(10.5d, users[0]["posts_avg_score"]);
        Assert.Null(users[2]["posts_sum_score"]);
        Assert.All(users, user => Assert.True(user.IsClean()));
    }

    [Fact]
    public void LoadsPivotAndThroughAggregatesWithTheirOwnBindings()
    {
        using var inner = OpenDatabase();
        var users = Model.Query<User>(inner).OrderBy("id").Get();
        using var db = new CountingDbConnection(inner);
        Model.Query<User>(db).WithCount<Post>("published", post => post.Where("published", 1))
            .WithPivotCount<Role>("roles").WithPivotExists<Role>("roles")
            .WithThroughCount<Comment, Post>("comments", comment => comment.Where("body", "!=", "exclude"))
            .LoadAggregates(users);
        Assert.Equal(1, db.ReaderCount);
        Assert.Equal(new object?[] { 1L, 1L, 0L }, users.Select(user => user["published_count"]));
        Assert.Equal(new object?[] { 2L, 1L, 0L }, users.Select(user => user["roles_count"]));
        Assert.Equal(new object?[] { true, true, false }, users.Select(user => user["roles_exists"]));
        Assert.Equal(new object?[] { 3L, 0L, 0L }, users.Select(user => user["comments_count"]));
    }

    [Fact]
    public void UsesTheLatestDuplicateAliasAndPreservesCachedAggregateOriginals()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        user["posts_count"] = 99L;
        user.SyncOriginalAttribute("posts_count");
        Model.Query<User>(db).WithCount<Post>("posts").WithCount<Post>("posts", post => post.Where("id", 1)).LoadAggregates(user);
        Assert.Equal(1L, user["posts_count"]);
        Assert.Equal(1L, user.GetOriginal("posts_count"));
        Assert.True(user.IsClean());
    }

    [Fact]
    public void RefreshesAggregatesInsideCallerTransactions()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        using (var transaction = db.BeginTransaction())
        {
            var post = new Post();
            post["user_id"] = 1L;
            post["score"] = 12L;
            post.Save(db, transaction);
            user.LoadAggregates(db, query => query.WithCount<Post>("posts"), transaction);
            Assert.Equal(3L, user["posts_count"]);
            transaction.Rollback();
        }
        user.LoadAggregates(db, query => query.WithCount<Post>("posts"));
        Assert.Equal(2L, user["posts_count"]);
        Assert.True(user.IsClean("posts_count"));
    }

    [Fact]
    public void SkipsEmptyInputsAndRejectsMissingPersistedRowsBeforeUpdatingModels()
    {
        using var closed = new SqliteConnection("Data Source=:memory:");
        var query = Model.Query<User>(closed).WithCount<Post>("posts");
        Assert.Empty(query.LoadAggregates(Array.Empty<User>()));
        var unsaved = new User();
        Assert.Same(unsaved, query.LoadAggregates(unsaved));
        using var db = OpenDatabase();
        var existing = Model.Find<User>(db, 1)!;
        existing["posts_count"] = 99L;
        var missing = Model.Hydrate<User>(new Dictionary<string, object?> { ["id"] = 999L });
        Assert.Throws<ModelNotFoundException>(() => Model.Query<User>(db).WithCount<Post>("posts").LoadAggregates(new[] { existing, missing }));
        Assert.Equal(99L, existing["posts_count"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, deleted_at TEXT); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, score INTEGER, published INTEGER, deleted_at TEXT); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, post_id INTEGER, body TEXT); " +
            "CREATE TABLE roles (id INTEGER PRIMARY KEY); CREATE TABLE role_user (user_id INTEGER, role_id INTEGER); " +
            "INSERT INTO users VALUES (1,'Alice',NULL),(2,'Bob',NULL),(3,'Carol',NULL); " +
            "INSERT INTO posts VALUES (1,1,10,1,NULL),(2,1,11,0,NULL),(3,2,5,1,NULL),(4,1,100,1,'2026-01-01'); " +
            "INSERT INTO comments VALUES (1,1,'one'),(2,1,'two'),(3,2,'three'); INSERT INTO roles VALUES (1),(2); " +
            "INSERT INTO role_user VALUES (1,1),(1,2),(2,2)";
        command.ExecuteNonQuery();
        return db;
    }
}
