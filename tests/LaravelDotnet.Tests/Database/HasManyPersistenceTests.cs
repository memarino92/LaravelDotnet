using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class HasManyPersistenceTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        protected override IReadOnlyCollection<string> Fillable => ["title"];
    }

    // DatabaseEloquentInverseRelationHasManyTest::testHasManyInverseRelationIsProperlySetToParentWhenSavingMany.
    [Fact]
    public void SavesManyModelsAndSetsTheirInverseRelation()
    {
        using var db = OpenDatabase();
        var user = new User();
        user["id"] = 7L;
        user.SetRelation("posts", Array.Empty<Post>());
        var posts = new[] { new Post(), new Post(), new Post() };
        var relation = user.HasMany<Post>(db).Inverse("user");
        var saved = relation.SaveMany(posts);
        Assert.Equal(3, relation.Count());
        Assert.Equal(posts.Length, saved.Count);
        for (var i = 0; i < posts.Length; i++)
        {
            Assert.Same(posts[i], saved[i]);
            Assert.True(posts[i].Exists);
            Assert.Equal(7L, posts[i]["user_id"]);
            Assert.Same(user, posts[i].GetRelation("user"));
        }
        Assert.Empty(Assert.IsType<Post[]>(user.GetRelation("posts")));
    }

    // DatabaseEloquentInverseRelationHasManyTest::testHasManyInverseRelationIsProperlySetToParentWhenCreatingMany.
    [Fact]
    public void CreatesManyWithGuardedAttributesAndParentKeys()
    {
        using var db = OpenDatabase();
        var user = new User();
        user["id"] = 7L;
        var relation = user.HasMany<Post>(db).Inverse("user");
        var created = relation.CreateMany(new[]
        {
            new Dictionary<string, object?> { ["title"] = "First", ["user_id"] = 99 },
            new Dictionary<string, object?> { ["title"] = "Second" }
        });
        Assert.Equal(new[] { "First", "Second" }, created.Select(post => post["title"]));
        Assert.All(created, post =>
        {
            Assert.Equal(7L, post["user_id"]);
            Assert.Same(user, post.GetRelation("user"));
            Assert.True(post.Exists);
        });
        Assert.Equal(2, relation.Count());
        Assert.Empty(relation.CreateMany([]));
        Assert.Empty(relation.SaveMany([]));
    }

    [Fact]
    public void ReparentsAnExistingModelAndUsesTheCurrentCustomParentKey()
    {
        using var db = OpenDatabase();
        var post = new Post();
        post["title"] = "First";
        post["user_id"] = 1L;
        post.Save(db);
        var user = new User();
        user["external_id"] = 2L;
        var relation = user.HasMany<Post>(db, "user_id", "external_id");
        user["external_id"] = 3L;
        Assert.Same(post, relation.Save(post));
        Assert.Equal(3L, Model.Find<Post>(db, post.GetKey()!)!["user_id"]);
        Assert.True(post.IsClean());
        Assert.Equal(1, Model.Query<Post>(db).Count());
    }

    [Fact]
    public void ReturnsNullForCancelledSaveAndContinuesSavingOtherModels()
    {
        using var db = OpenDatabase();
        var user = new User();
        user["id"] = 7L;
        var events = new EventDispatcher();
        events.Listen("eloquent.saving: " + typeof(Post).FullName, (Func<EventContext, object?>)(context =>
        {
            var post = Assert.IsType<Post>(context.Payload[0]);
            Assert.Equal(7L, post["user_id"]);
            Assert.Same(user, post.GetRelation("user"));
            return !Equals(post["title"], "cancel");
        }));
        user.EventDispatcher = events;
        var relation = user.HasMany<Post>(db).Inverse("user");
        var cancelled = new Post();
        cancelled["title"] = "cancel";
        Assert.Null(relation.Save(cancelled));
        Assert.False(cancelled.Exists);
        var other = new Post();
        relation.SaveMany([cancelled, other]);
        Assert.True(other.Exists);
        Assert.False(cancelled.Exists);
        Assert.Equal(1, relation.Count());
    }

    [Fact]
    public void UsesTheCallerOwnedTransaction()
    {
        using var db = OpenDatabase();
        var user = new User();
        user["id"] = 7L;
        using (var transaction = db.BeginTransaction())
        {
            var relation = user.HasMany<Post>(db, transaction: transaction);
            Assert.NotNull(relation.Save(new Post()));
            Assert.Equal(1, relation.Count());
            transaction.Rollback();
        }
        Assert.Equal(0, Model.Query<Post>(db).Count());
    }

    [Fact]
    public void CachesTheInverseParentWhenQueryingChildren()
    {
        using var db = OpenDatabase();
        var user = new User();
        user["id"] = 7L;
        user.HasMany<Post>(db).Create(new Dictionary<string, object?> { ["title"] = "First" });
        Assert.False(Assert.Single(user.HasMany<Post>(db).Get()).RelationLoaded("user"));
        var loaded = user.HasMany<Post>(db).Inverse("user").Get();
        Assert.Same(user, Assert.Single(loaded).GetRelation("user"));
        Assert.Same(user, user.HasMany<Post>(db).Inverse("user").First()!.GetRelation("user"));
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, title TEXT)";
        command.ExecuteNonQuery();
        return db;
    }
}
