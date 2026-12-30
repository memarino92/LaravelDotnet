using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentPolymorphicRelationsIntegrationTest::testCreation and testEagerLoading;
// MorphToMany pivot type constraints and MorphPivot composite-key persistence.
public sealed class PolymorphicManyToManyTests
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
    private sealed class Tag : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }

    [Fact]
    public void AttachesAndRetrievesBothDirectionsWithoutMixingParentTypes()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var video = Model.Find<Video>(db, 1)!;
        var relation = post.MorphToMany<Tag>(db, "taggable");
        Assert.Equal("taggables", relation.PivotTable);
        Assert.Equal("taggable_id", relation.ForeignPivotKey);
        Assert.Equal("tag_id", relation.RelatedPivotKey);
        Assert.Equal("taggable_type", relation.MorphType);
        Assert.False(relation.IsInverse);
        relation.AttachMany(new[] { 1, 2 });
        video.MorphToMany<Tag>(db, "taggable").Attach(1);
        Assert.Equal(2, relation.Count());
        Assert.Equal(1, video.MorphToMany<Tag>(db, "taggable").Count());
        var tag = Model.Find<Tag>(db, 1)!;
        var inverse = tag.MorphedByMany<Post>(db, "taggable");
        Assert.True(inverse.IsInverse);
        Assert.Equal("post", inverse.MorphClass);
        Assert.Equal(1L, Assert.Single(inverse.Get()).GetKey());
        Assert.Equal(1L, Assert.Single(tag.MorphedByMany<Video>(db, "taggable").Get()).GetKey());
        Assert.Empty(new Post().MorphToMany<Tag>(db, "taggable").Get());
    }

    [Fact]
    public void ScopesSyncToggleUpdateAndDetachToTheCorrectType()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var video = Model.Find<Video>(db, 1)!;
        var relation = post.MorphToMany<Tag>(db, "taggable");
        relation.AttachMany(new[] { 1, 2 });
        video.MorphToMany<Tag>(db, "taggable").Attach(1, new Dictionary<string, object?> { ["flag"] = "video" });
        Assert.Equal(1, relation.UpdateExistingPivot(1, new Dictionary<string, object?> { ["flag"] = "post" }));
        var changes = relation.Sync(new[] { 2, 3 });
        Assert.Equal(new object?[] { 1L }, changes.Detached);
        Assert.Equal(new object?[] { 3L }, changes.Attached);
        relation.Toggle(new[] { 1, 2 });
        Assert.Equal(new object?[] { 1L, 3L }, relation.OrderBy("tags.id").Get().Select(tag => tag.GetKey()));
        Assert.Equal(2, relation.Detach());
        var remaining = Assert.Single(video.MorphToMany<Tag>(db, "taggable").WithPivot("flag").Get());
        Assert.Equal("video", Assert.IsType<Pivot>(remaining.GetRelation("pivot"))["flag"]);
        Assert.Equal(3, Model.Query<Tag>(db).Count());
    }

    [Fact]
    public void PivotSaveFreshRefreshAndDeleteIncludeTheMorphType()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var video = Model.Find<Video>(db, 1)!;
        post.MorphToMany<Tag>(db, "taggable").Attach(1, new Dictionary<string, object?> { ["flag"] = "post" });
        video.MorphToMany<Tag>(db, "taggable").Attach(1, new Dictionary<string, object?> { ["flag"] = "video" });
        var pivot = Assert.IsType<Pivot>(post.MorphToMany<Tag>(db, "taggable").WithPivot("flag").First()!.GetRelation("pivot"));
        Assert.Equal("taggable_type", pivot.MorphType);
        Assert.Equal("post", pivot.MorphDiscriminator);
        Assert.Equal("post", pivot["taggable_type"]);
        pivot["flag"] = "changed";
        Assert.True(pivot.Save(db));
        var fresh = Assert.IsType<Pivot>(pivot.Fresh(db));
        Assert.Equal("post", fresh.MorphDiscriminator);
        Assert.Equal("changed", fresh["flag"]);
        pivot.Refresh(db);
        Assert.Equal("changed", pivot["flag"]);
        Assert.True(pivot.Delete(db));
        Assert.Empty(post.MorphToMany<Tag>(db, "taggable").Get());
        Assert.Equal("video", Assert.IsType<Pivot>(video.MorphToMany<Tag>(db, "taggable").WithPivot("flag").First()!.GetRelation("pivot"))["flag"]);
    }

    [Fact]
    public void BatchesForwardAndInverseEagerLoadsAndCachesEmptyArrays()
    {
        using var inner = OpenDatabase();
        Model.Find<Post>(inner, 1)!.MorphToMany<Tag>(inner, "taggable").AttachMany(new[] { 1, 2 });
        Model.Find<Post>(inner, 2)!.MorphToMany<Tag>(inner, "taggable").Attach(1);
        Model.Find<Video>(inner, 1)!.MorphToMany<Tag>(inner, "taggable").Attach(1);
        using var db = new CountingDbConnection(inner);
        var posts = Model.Query<Post>(db).OrderBy("id").WithMorphToMany<Tag>("tags", "taggable").Get();
        Assert.Equal(2, db.ReaderCount);
        Assert.Equal(2, Assert.IsType<Tag[]>(posts[0].GetRelation("tags")).Length);
        Assert.Single(Assert.IsType<Tag[]>(posts[1].GetRelation("tags")));
        Assert.Empty(Assert.IsType<Tag[]>(posts[2].GetRelation("tags")));
        var tags = Model.Query<Tag>(db).OrderBy("id").WithMorphedByMany<Post>("posts", "taggable")
            .WithMorphedByMany<Video>("videos", "taggable").Get();
        Assert.Equal(5, db.ReaderCount);
        Assert.Equal(2, Assert.IsType<Post[]>(tags[0].GetRelation("posts")).Length);
        Assert.Single(Assert.IsType<Video[]>(tags[0].GetRelation("videos")));
        Assert.Empty(Assert.IsType<Video[]>(tags[1].GetRelation("videos")));
        Assert.Empty(Assert.IsType<Post[]>(tags[2].GetRelation("posts")));
    }

    [Fact]
    public void EagerLimitsAndPivotAliasesRetainTypeMetadata()
    {
        using var db = OpenDatabase();
        Model.Find<Post>(db, 1)!.MorphToMany<Tag>(db, "taggable").AttachMany(new[] { 1, 2 });
        Model.Find<Post>(db, 2)!.MorphToMany<Tag>(db, "taggable").AttachMany(new[] { 1, 3 });
        Model.Find<Video>(db, 1)!.MorphToMany<Tag>(db, "taggable").Attach(3);
        var posts = Model.Query<Post>(db).OrderBy("id").WithMorphToMany<Tag>("tags", "taggable", configure: relation =>
        {
            relation.As("membership");
            relation.OrderBy("tags.id", "desc").Limit(1);
        }).Get();
        var first = Assert.Single(Assert.IsType<Tag[]>(posts[0].GetRelation("tags")));
        var second = Assert.Single(Assert.IsType<Tag[]>(posts[1].GetRelation("tags")));
        Assert.Equal(2L, first.GetKey());
        Assert.Equal(3L, second.GetKey());
        Assert.Equal("post", Assert.IsType<Pivot>(first.GetRelation("membership")).MorphDiscriminator);
        Assert.False(first.RelationLoaded("pivot"));
    }

    [Fact]
    public void InverseWritesDoNotAffectLinksToOtherParentTypes()
    {
        using var db = OpenDatabase();
        var tag = Model.Find<Tag>(db, 1)!;
        tag.MorphedByMany<Post>(db, "taggable").Attach(1);
        tag.MorphedByMany<Video>(db, "taggable").Attach(1);
        var changes = tag.MorphedByMany<Post>(db, "taggable").Sync(new[] { 2 });
        Assert.Equal(new object?[] { 1L }, changes.Detached);
        Assert.Equal(new object?[] { 2L }, changes.Attached);
        Assert.Equal(2L, Assert.Single(tag.MorphedByMany<Post>(db, "taggable").Get()).GetKey());
        Assert.Equal(1L, Assert.Single(tag.MorphedByMany<Video>(db, "taggable").Get()).GetKey());
    }

    [Fact]
    public void SupportsCustomTablesColumnsAndStringKeysInBothDirections()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var video = Model.Find<Video>(db, 1)!;
        var relation = post.MorphToMany<Tag>(db, "labelable", "links", "owner_code", "tag_code", "code", "code", "owner_type");
        relation.Attach("t1");
        video.MorphToMany<Tag>(db, "labelable", "links", "owner_code", "tag_code", "code", "code", "owner_type").Attach("t1");
        Assert.Equal(1L, Assert.Single(relation.Get()).GetKey());
        var tag = Model.Find<Tag>(db, 1)!;
        var inverse = tag.MorphedByMany<Post>(db, "labelable", "links", "tag_code", "owner_code", "code", "code", "owner_type");
        Assert.Equal(1L, Assert.Single(inverse.Get()).GetKey());
        var pivot = Assert.IsType<Pivot>(inverse.First()!.GetRelation("pivot"));
        Assert.Equal("shared", pivot["owner_code"]);
        Assert.Equal("post", pivot.MorphDiscriminator);
        Assert.True(pivot.Delete(db));
        Assert.Single(video.MorphToMany<Tag>(db, "labelable", "links", "owner_code", "tag_code", "code", "code", "owner_type").Get());
    }

    [Fact]
    public void UsesCallerTransactionsForPolymorphicWritesAndEagerLoads()
    {
        using var db = OpenDatabase();
        using (var transaction = db.BeginTransaction())
        {
            Model.Find<Post>(db, 1, transaction)!.MorphToMany<Tag>(db, "taggable", transaction: transaction).Attach(1);
            var post = Model.Query<Post>(db, transaction).WithMorphToMany<Tag>("tags", "taggable").Find(1)!;
            Assert.Single(Assert.IsType<Tag[]>(post.GetRelation("tags")));
            transaction.Rollback();
        }
        Assert.Empty(Model.Find<Post>(db, 1)!.MorphToMany<Tag>(db, "taggable").Get());
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE posts (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE videos (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE tags (id INTEGER PRIMARY KEY, code TEXT, deleted_at TEXT); " +
            "CREATE TABLE taggables (taggable_id INTEGER, taggable_type TEXT, tag_id INTEGER, flag TEXT, UNIQUE(taggable_id,taggable_type,tag_id)); " +
            "CREATE TABLE links (owner_code TEXT, owner_type TEXT, tag_code TEXT); " +
            "INSERT INTO posts VALUES (1,'shared'),(2,'p2'),(3,'p3'); INSERT INTO videos VALUES (1,'shared'); " +
            "INSERT INTO tags VALUES (1,'t1',NULL),(2,'t2',NULL),(3,'t3',NULL)";
        command.ExecuteNonQuery();
        return db;
    }
}
