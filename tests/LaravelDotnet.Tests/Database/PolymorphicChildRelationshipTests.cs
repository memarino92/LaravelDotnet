using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentMorphTest::testMorphOneSetsProperConstraints, testMorphManySetsProperConstraints,
// testMorphOneEagerConstraintsAreProperlyAdded and testMorphManyEagerConstraintsAreProperlyAdded.
public sealed class PolymorphicChildRelationshipTests
{
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        public override string MorphClass => "post";
    }
    private sealed class Video : Model
    {
        public override bool Timestamps => false;
        public override string MorphClass => "video";
    }
    private sealed class Comment : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["body"];
    }

    [Fact]
    public void IsolatesParentTypesThatHaveTheSameKey()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var video = Model.Find<Video>(db, 1)!;
        var relation = post.MorphMany<Comment>(db, "commentable").Inverse("commentable");
        Assert.Equal("commentable_type", relation.MorphType);
        Assert.Equal("post", relation.MorphClass);
        Assert.Equal("commentable_id", relation.ForeignKeyName);
        Assert.Equal(2, relation.Count());
        Assert.Equal("V1", Assert.Single(video.MorphMany<Comment>(db, "commentable").Get())["body"]);
        Assert.All(relation.Get(), comment =>
        {
            Assert.Equal("post", comment["commentable_type"]);
            Assert.Same(post, comment.GetRelation("commentable"));
        });
        Assert.Empty(new Post().MorphMany<Comment>(db, "commentable").Get());
        Assert.Equal("P1", post.MorphOne<Comment>(db, "commentable").GetResults()!["body"]);
    }

    [Fact]
    public void ForcesBothParentFieldsAfterGuardedFillingAndBeforeSavingEvents()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var events = new EventDispatcher();
        events.Listen("eloquent.saving: " + typeof(Comment).FullName, (Action<EventContext>)(context =>
        {
            var comment = Assert.IsType<Comment>(context.Payload[0]);
            Assert.Equal(1L, comment["commentable_id"]);
            Assert.Equal("post", comment["commentable_type"]);
            Assert.Same(post, comment.GetRelation("commentable"));
        }));
        post.EventDispatcher = events;
        var relation = post.MorphMany<Comment>(db, "commentable").Inverse("commentable");
        var created = relation.CreateMany([
            new Dictionary<string, object?> { ["body"] = "New", ["commentable_type"] = "video", ["commentable_id"] = 99 },
            new Dictionary<string, object?> { ["body"] = "Other" }
        ]);
        Assert.Equal(2, created.Count);
        Assert.All(created, comment => Assert.True(comment.Exists));
        Assert.Equal(4, relation.Count());
        Assert.Equal(1, Model.Find<Video>(db, 1)!.MorphMany<Comment>(db, "commentable").Count());
    }

    [Fact]
    public void ReparentsExistingChildrenAndPersistsBothTypeAndId()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 2)!;
        var comment = Model.Find<Comment>(db, 2)!;
        Assert.Same(comment, post.MorphOne<Comment>(db, "commentable").Save(comment));
        var reloaded = Model.Find<Comment>(db, 2)!;
        Assert.Equal(2L, reloaded["commentable_id"]);
        Assert.Equal("post", reloaded["commentable_type"]);
        Assert.Empty(Model.Find<Video>(db, 1)!.MorphMany<Comment>(db, "commentable").Get());
    }

    [Fact]
    public void EagerLoadsInOneRelatedQueryWithPerParentLimitsAndTypeFiltering()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var posts = Model.Query<Post>(db).OrderBy("id").WithMorphMany<Comment>("comments", "commentable",
            configure: query => query.OrderBy("id", "desc").Limit(1)).Get();
        Assert.Equal(2, db.ReaderCount);
        Assert.Equal("P2", Assert.Single(Assert.IsType<Comment[]>(posts[0].GetRelation("comments")))["body"]);
        Assert.Equal("P3", Assert.Single(Assert.IsType<Comment[]>(posts[1].GetRelation("comments")))["body"]);
        Assert.Empty(Assert.IsType<Comment[]>(posts[2].GetRelation("comments")));
        var video = Model.Query<Video>(db).WithMorphMany<Comment>("comments", "commentable").First()!;
        Assert.Equal("V1", Assert.Single(Assert.IsType<Comment[]>(video.GetRelation("comments")))["body"]);
    }

    [Fact]
    public void BuildsTypedMorphOneDefaultsForDirectAndEagerResults()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 3)!;
        var direct = post.MorphOne<Comment>(db, "commentable").Inverse("commentable")
            .WithDefault(new Dictionary<string, object?> { ["body"] = "Default" }).GetResults()!;
        Assert.False(direct.Exists);
        Assert.Equal(3L, direct["commentable_id"]);
        Assert.Equal("post", direct["commentable_type"]);
        Assert.Same(post, direct.GetRelation("commentable"));
        var posts = Model.Query<Post>(db).OrderBy("id").WithMorphOne<Comment>("comment", "commentable",
            configure: query => query.OrderBy("id", "desc"),
            defaultModel: ModelDefault<Comment>.Configure((comment, parent) =>
            {
                Assert.Equal(parent.GetKey(), comment["commentable_id"]);
                Assert.Equal("post", comment["commentable_type"]);
                comment["body"] = "Default";
            })).Get();
        Assert.Equal("P2", Assert.IsType<Comment>(posts[0].GetRelation("comment"))["body"]);
        var missing = Assert.IsType<Comment>(posts[2].GetRelation("comment"));
        Assert.False(missing.Exists);
        Assert.Equal("Default", missing["body"]);
        Assert.Equal(3L, missing["commentable_id"]);
    }

    [Fact]
    public void SupportsCustomColumnsAndStringLocalKeys()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var video = Model.Find<Video>(db, 1)!;
        var related = post.MorphMany<Comment>(db, "owner", "owner_type", "owner_code", "code");
        var created = related.Create(new Dictionary<string, object?> { ["body"] = "Custom post" });
        video.MorphMany<Comment>(db, "owner", "owner_type", "owner_code", "code")
            .Create(new Dictionary<string, object?> { ["body"] = "Custom video" });
        Assert.Equal("shared", created["owner_code"]);
        Assert.Equal("post", created["owner_type"]);
        Assert.Equal("Custom post", Assert.Single(related.Get())["body"]);
        var eager = Model.Query<Post>(db).WithMorphMany<Comment>("custom", "owner", "owner_type", "owner_code", "code").Find(1)!;
        Assert.Equal("Custom post", Assert.Single(Assert.IsType<Comment[]>(eager.GetRelation("custom")))["body"]);
    }

    [Fact]
    public void HonorsRelatedSoftDeleteOptionsAndCallerTransactions()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        Assert.Equal(3, post.MorphMany<Comment>(db, "commentable").WithTrashed().Count());
        var deleted = Model.Query<Post>(db).WithMorphMany<Comment>("comments", "commentable",
            configure: query => query.OnlyTrashed()).Find(1)!;
        Assert.Equal("Deleted", Assert.Single(Assert.IsType<Comment[]>(deleted.GetRelation("comments")))["body"]);
        using (var transaction = db.BeginTransaction())
        {
            post.MorphMany<Comment>(db, "commentable", transaction: transaction)
                .Create(new Dictionary<string, object?> { ["body"] = "Transactional" });
            Assert.Equal(3, post.MorphMany<Comment>(db, "commentable", transaction: transaction).Count());
            transaction.Rollback();
        }
        Assert.Equal(2, post.MorphMany<Comment>(db, "commentable").Count());
    }

    [Fact]
    public void SkipsEagerQueriesForMissingParentsAndCreatesDefaultsWithoutAParentKey()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        Assert.Empty(Model.Query<Post>(db).Where("id", 99).WithMorphMany<Comment>("comments", "commentable").Get());
        Assert.Equal(1, db.ReaderCount);
        using var closed = new SqliteConnection("Data Source=:memory:");
        var model = new Post().MorphOne<Comment>(closed, "commentable").WithDefault().GetResults()!;
        Assert.Null(model["commentable_id"]);
        Assert.Equal("post", model["commentable_type"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE posts (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE videos (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, commentable_id INTEGER, commentable_type TEXT, body TEXT, " +
            "owner_code TEXT, owner_type TEXT, deleted_at TEXT); " +
            "INSERT INTO posts VALUES (1,'shared'),(2,'p2'),(3,'p3'); INSERT INTO videos VALUES (1,'shared'); " +
            "INSERT INTO comments (id,commentable_id,commentable_type,body,deleted_at) VALUES " +
            "(1,1,'post','P1',NULL),(2,1,'video','V1',NULL),(3,1,'post','P2',NULL),(4,2,'post','P3',NULL)," +
            "(5,NULL,'post','Orphan',NULL),(6,1,'post','Deleted','2026-01-01')";
        command.ExecuteNonQuery();
        return db;
    }
}
