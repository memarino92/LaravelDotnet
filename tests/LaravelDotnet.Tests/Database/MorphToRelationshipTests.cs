using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentMorphToTest: lookup dictionary, association/dissociation, defaults and strict-map cases.
public sealed class MorphToRelationshipTests
{
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        public override string MorphClass => "post";
    }
    private sealed class Video : Model
    {
        public override bool Timestamps => false;
        public override string MorphClass => "video";
    }
    private sealed class Comment : Model { public override bool Timestamps => false; }
    private sealed class Unmapped : Model { }
    private static MorphMap Types() => new MorphMap().Register<Post>().Register<Video>();

    [Fact]
    public void ResolvesDifferentOwnerTypesWithEqualIds()
    {
        using var db = OpenDatabase();
        var types = Types();
        var post = Model.Find<Comment>(db, 1)!.MorphTo(db, "commentable", types).GetResults();
        var video = Model.Find<Comment>(db, 2)!.MorphTo(db, "commentable", types).GetResults();
        Assert.Equal("Post", Assert.IsType<Post>(post)["title"]);
        Assert.Equal("Video", Assert.IsType<Video>(video)["title"]);
        Assert.Null(Model.Find<Comment>(db, 4)!.MorphTo(db, "commentable", types).GetResults());
        Assert.Null(Model.Find<Comment>(db, 5)!.MorphTo(db, "commentable", types).GetResults());
    }

    [Fact]
    public void BatchesOneQueryPerTypeAndSharesMatchingOwnerInstances()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var comments = Model.Query<Comment>(db).OrderBy("id").WithMorphTo("commentable", Types()).Get();
        Assert.Equal(3, db.ReaderCount);
        Assert.All(comments, comment => Assert.True(comment.RelationLoaded("commentable")));
        Assert.IsType<Post>(comments[0].GetRelation("commentable"));
        Assert.IsType<Video>(comments[1].GetRelation("commentable"));
        Assert.Same(comments[0].GetRelation("commentable"), comments[2].GetRelation("commentable"));
        Assert.Null(comments[3].GetRelation("commentable"));
        Assert.Null(comments[4].GetRelation("commentable"));
        Assert.Null(comments[6].GetRelation("commentable"));
        Assert.Contains("\"title\":\"Post\"", comments[0].ToJson());
    }

    [Fact]
    public void AssociatesAndDissociatesBothFieldsWithoutAutomaticallySaving()
    {
        using var db = OpenDatabase();
        var child = Model.Find<Comment>(db, 1)!;
        var video = Model.Find<Video>(db, 1)!;
        var relation = child.MorphTo(db, "commentable", Types());
        Assert.Same(child, relation.Associate(video));
        Assert.Equal(1L, child["commentable_id"]);
        Assert.Equal("video", child["commentable_type"]);
        Assert.Same(video, child.GetRelation("commentable"));
        Assert.Equal("post", Model.Find<Comment>(db, 1)!["commentable_type"]);
        child.Save(db);
        Assert.IsType<Video>(Model.Find<Comment>(db, 1)!.MorphTo(db, "commentable", Types()).GetResults());
        Assert.Same(child, relation.Dissociate());
        Assert.Null(child["commentable_id"]);
        Assert.Null(child["commentable_type"]);
        Assert.True(child.RelationLoaded("commentable"));
        Assert.Null(child.GetRelation("commentable"));
        relation.Associate(video);
        relation.Associate(null);
        Assert.Null(child.GetRelation("commentable"));
        Assert.Null(child["commentable_type"]);
    }

    [Fact]
    public void AppliesTypedConstraintsAndSoftDeleteOverrides()
    {
        using var db = OpenDatabase();
        var comments = Model.Query<Comment>(db).OrderBy("id").WithMorphTo("commentable", Types(), configure: relation =>
            relation.Constrain<Post>(query => query.Where("visible", 1))).Get();
        Assert.Null(comments[5].GetRelation("commentable"));
        Assert.Null(comments[6].GetRelation("commentable"));
        Assert.IsType<Video>(comments[1].GetRelation("commentable"));
        var deleted = Model.Find<Comment>(db, 7)!;
        Assert.IsType<Post>(deleted.MorphTo(db, "commentable", Types()).WithTrashed().GetResults());
        var included = Model.Query<Comment>(db).WithMorphTo("commentable", Types(), configure: relation => relation.WithTrashed()).Find(7)!;
        Assert.IsType<Post>(included.GetRelation("commentable"));
    }

    [Fact]
    public void CreatesTypedDefaultsWithoutQueriesWhenTheForeignKeyIsNull()
    {
        using var closed = new SqliteConnection("Data Source=:memory:");
        var child = new Comment();
        child["commentable_type"] = "post";
        var relation = child.MorphTo(closed, "commentable", Types()).WithDefault(new Dictionary<string, object?> { ["title"] = "Guest" });
        var result = Assert.IsType<Post>(relation.GetResults());
        Assert.False(result.Exists);
        Assert.Equal("Guest", result["title"]);
        Assert.Null(relation.WithDefault(false).GetResults());
        child["commentable_type"] = null;
        var explicitDefault = relation.WithDefault(ModelDefault<Video>.Configure((video, parent) =>
        { Assert.Same(child, parent); video["title"] = "Default video"; })).GetResults();
        Assert.Equal("Default video", Assert.IsType<Video>(explicitDefault)["title"]);
    }

    [Fact]
    public void EagerDefaultsAreInitializedPerChildBeforeMatching()
    {
        using var db = OpenDatabase();
        var initialized = 0;
        var comments = Model.Query<Comment>(db).OrderBy("id").WithMorphTo("commentable", Types(), configure: relation =>
            relation.WithDefault((model, _) => { model["title"] = "Guest"; initialized++; })).Get();
        Assert.Equal(8, initialized);
        Assert.Equal("Post", Assert.IsType<Post>(comments[0].GetRelation("commentable"))["title"]);
        Assert.Equal("Guest", Assert.IsType<Post>(comments[3].GetRelation("commentable"))["title"]);
        Assert.False(Assert.IsType<Post>(comments[3].GetRelation("commentable")).Exists);
        Assert.NotNull(comments[4].GetRelation("commentable"));
        Assert.False(Assert.IsAssignableFrom<Model>(comments[4].GetRelation("commentable")).Exists);
    }

    [Fact]
    public void SupportsCustomColumnsAndOwnerKeys()
    {
        using var db = OpenDatabase();
        var child = new Comment();
        var relation = child.MorphTo(db, "owner", Types(), "owner_type", "owner_code", "code");
        var owner = Model.Find<Post>(db, 1)!;
        relation.Associate(owner);
        Assert.Equal("shared", child["owner_code"]);
        Assert.Equal("post", child["owner_type"]);
        Assert.IsType<Post>(relation.GetResults());
        child.Save(db);
        var eager = Model.Query<Comment>(db).WithMorphTo("owner", Types(), "owner_type", "owner_code", "code").Find(child.GetKey()!)!;
        Assert.Equal("Post", Assert.IsType<Post>(eager.GetRelation("owner"))["title"]);
    }

    [Fact]
    public void RejectsUnknownTypesAndDuplicateRegistrationsExplicitly()
    {
        using var db = OpenDatabase();
        var child = new Comment();
        child["commentable_id"] = 1;
        child["commentable_type"] = "unknown";
        var types = Types();
        Assert.Contains("not registered", Assert.Throws<InvalidOperationException>(() => child.MorphTo(db, "commentable", types).GetResults()).Message);
        Assert.Throws<InvalidOperationException>(() => child.MorphTo(db, "commentable", types).Associate(new Unmapped()));
        Assert.Throws<InvalidOperationException>(() => types.Register<Post>("other"));
        Assert.Throws<InvalidOperationException>(() => types.Register<Unmapped>("post"));
    }

    [Fact]
    public void SupportsZeroDiscriminatorsAndSkipsQueriesForMissingKeys()
    {
        using var db = OpenDatabase();
        var zero = new MorphMap().Register<Post>("0");
        var child = new Comment();
        child["commentable_type"] = 0;
        child["commentable_id"] = 1;
        Assert.IsType<Post>(child.MorphTo(db, "commentable", zero).GetResults());
        using var counted = new CountingDbConnection(db);
        Assert.Empty(Model.Query<Comment>(counted).Where("id", 99).WithMorphTo("commentable", Types()).Get());
        Assert.Equal(1, counted.ReaderCount);
        var nullChild = Model.Query<Comment>(counted).WithMorphTo("commentable", Types()).Find(5)!;
        Assert.Null(nullChild.GetRelation("commentable"));
        Assert.Equal(2, counted.ReaderCount);
    }

    [Fact]
    public void UsesRegistrationConstraintsAndCallerTransactions()
    {
        using var db = OpenDatabase();
        var restricted = new MorphMap().Register<Post>(configure: query => query.Where("visible", 1)).Register<Video>();
        Assert.Null(Model.Find<Comment>(db, 6)!.MorphTo(db, "commentable", restricted).GetResults());
        using var transaction = db.BeginTransaction();
        var post = Model.Find<Post>(db, 1, transaction)!;
        post["title"] = "Uncommitted";
        post.Save(db, transaction);
        var child = Model.Query<Comment>(db, transaction).WithMorphTo("commentable", Types()).Find(1)!;
        Assert.Equal("Uncommitted", Assert.IsType<Post>(child.GetRelation("commentable"))["title"]);
        transaction.Rollback();
        Assert.Equal("Post", Model.Find<Post>(db, 1)!["title"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE posts (id INTEGER PRIMARY KEY, code TEXT, title TEXT, visible INTEGER, deleted_at TEXT); " +
            "CREATE TABLE videos (id INTEGER PRIMARY KEY, code TEXT, title TEXT); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, commentable_id INTEGER, commentable_type TEXT, owner_code TEXT, owner_type TEXT); " +
            "INSERT INTO posts VALUES (1,'shared','Post',1,NULL),(2,'p2','Hidden',0,NULL),(3,'p3','Deleted',1,'2026-01-01'); " +
            "INSERT INTO videos VALUES (1,'shared','Video'); " +
            "INSERT INTO comments (id,commentable_id,commentable_type) VALUES " +
            "(1,1,'post'),(2,1,'video'),(3,1,'post'),(4,99,'post'),(5,NULL,NULL),(6,2,'post'),(7,3,'post'),(8,NULL,'post')";
        command.ExecuteNonQuery();
        return db;
    }
}
