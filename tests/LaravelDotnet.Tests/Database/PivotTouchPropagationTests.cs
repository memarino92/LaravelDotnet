using System.Data.Common;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// EloquentBelongsToManyTest::testTouchingParent/testTouchingRelatedModelsOnSync/
// testNoTouchingHappensIfNotConfigured/testCanRetrieveRelatedIds/testCanTouchRelatedModels.
public sealed class PivotTouchPropagationTests
{
    private const string Before = "2020-01-01 00:00:00";
    private const string After = "2026-03-26 00:00:00";
    private class Timed : Model
    {
        protected override IReadOnlyCollection<string> Guarded => [];
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class Post : Timed
    {
        public override string Table => "posts";
        protected override IReadOnlyCollection<string> TouchedRelations => ["touchingTags"];
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "touchingTags" => BelongsToMany<TouchingTag>(connection, "post_tag", "post_id", "tag_id", transaction: transaction),
            "labels" => BelongsToMany<Tag>(connection, "post_tag", "post_id", "tag_id", transaction: transaction),
            _ => base.BuildRelationship(name, connection, transaction)
        };
    }
    private class Tag : Timed { public override string Table => "tags"; }
    private sealed class TouchingTag : Tag
    {
        protected override IReadOnlyCollection<string> TouchedRelations => ["posts"];
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "posts" => BelongsToMany<Post>(connection, "post_tag", "tag_id", "post_id", transaction: transaction),
            _ => base.BuildRelationship(name, connection, transaction)
        };
    }

    [Fact]
    public void AttachingTouchesConfiguredParentAndItsRelatedModels()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var relation = post.BelongsToMany<TouchingTag>(db, "post_tag", "post_id", "tag_id");
        Assert.Equal("touchingTags", relation.RelationName);
        Assert.Equal("posts", relation.InverseRelationName);
        relation.Attach(1);
        Assert.Equal(After, Model.Find<Post>(db, 1)!["updated_at"]);
        Assert.Equal(After, Model.Find<Tag>(db, 1)!["updated_at"]);
        Assert.Equal(Before, Model.Find<Tag>(db, 2)!["updated_at"]);
    }

    [Fact]
    public void SyncTouchesBothSidesOnceAfterTheWholeBatchAndSkipsNoOpSyncs()
    {
        using var db = OpenDatabase();
        var tag = Model.Find<TouchingTag>(db, 1)!;
        var events = new EventDispatcher();
        var saves = 0;
        tag.EventDispatcher = events;
        events.Listen("eloquent.saved: " + typeof(TouchingTag).FullName, _ => { saves++; });
        var relation = tag.BelongsToMany<Post>(db, "post_tag", "tag_id", "post_id");
        var changes = relation.Sync(new[] { 1, 2 });
        Assert.Equal(new object?[] { 1L, 2L }, changes.Attached);
        Assert.Equal(1, saves);
        Assert.Equal(After, Model.Find<Tag>(db, 1)!["updated_at"]);
        Assert.Equal(After, Model.Find<Post>(db, 1)!["updated_at"]);
        Assert.Equal(After, Model.Find<Post>(db, 2)!["updated_at"]);
        relation.Sync(new[] { 1, 2 });
        relation.SyncWithoutDetaching(Array.Empty<int>());
        Assert.Equal(1, saves);
    }

    [Fact]
    public void UnconfiguredPivotMutationsDoNotTouchEitherSide()
    {
        using var db = OpenDatabase();
        var tag = Model.Find<Tag>(db, 1)!;
        tag.BelongsToMany<Post>(db, "post_tag", "tag_id", "post_id").Sync(new[] { 1 });
        Assert.Equal(Before, Model.Find<Tag>(db, 1)!["updated_at"]);
        Assert.Equal(Before, Model.Find<Post>(db, 1)!["updated_at"]);
    }

    [Theory]
    [InlineData("attach")]
    [InlineData("attach-many")]
    [InlineData("detach")]
    [InlineData("detach-many")]
    [InlineData("detach-all")]
    [InlineData("update")]
    [InlineData("toggle")]
    [InlineData("toggle-records")]
    [InlineData("save")]
    [InlineData("create")]
    public void ExplicitTouchFalsePreventsMutationPropagation(string operation)
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var relation = post.BelongsToMany<TouchingTag>(db, "post_tag", "post_id", "tag_id");
        relation.Attach(1, touch: false);
        switch (operation)
        {
            case "attach": relation.Attach(2, touch: false); break;
            case "attach-many": relation.AttachMany(new[] { 2, 3 }, touch: false); break;
            case "detach": Assert.Equal(1, relation.Detach(1, touch: false)); break;
            case "detach-many": Assert.Equal(1, relation.DetachMany(new[] { 1 }, touch: false)); break;
            case "detach-all": Assert.Equal(1, relation.Detach(touch: false)); break;
            case "update": Assert.Equal(1, relation.UpdateExistingPivot(1, new Dictionary<string, object?> { ["active"] = 0 }, touch: false)); break;
            case "toggle": relation.Toggle(new[] { 1, 2 }, touch: false); break;
            case "toggle-records": relation.ToggleRecords([new(1), new(2)], touch: false); break;
            case "save":
                Model.Find<Post>(db, 2)!.BelongsToMany<TouchingTag>(db, "post_tag", "post_id", "tag_id").Attach(2, touch: false);
                var tag = Model.Find<TouchingTag>(db, 2)!;
                tag["name"] = "Saved";
                Assert.Same(tag, relation.Save(tag, touch: false));
                break;
            case "create": Assert.True(relation.Create(new Dictionary<string, object?> { ["name"] = "Created" }, null, touch: false).Exists); break;
        }
        Assert.Equal(Before, Model.Find<Post>(db, 1)!["updated_at"]);
        Assert.Equal(Before, Model.Find<Post>(db, 2)!["updated_at"]);
        Assert.Equal(Before, Model.Find<Tag>(db, 1)!["updated_at"]);
    }

    [Theory]
    [InlineData("detach")]
    [InlineData("update")]
    [InlineData("toggle")]
    [InlineData("sync-update")]
    [InlineData("sync-detach")]
    public void MutationsPropagateOnceToParentAndRemainingMembership(string operation)
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var relation = post.BelongsToMany<TouchingTag>(db, "post_tag", "post_id", "tag_id");
        relation.AttachMany(new[] { 1, 2 }, touch: false);
        var events = new EventDispatcher();
        var saves = 0;
        post.EventDispatcher = events;
        events.Listen("eloquent.saved: " + typeof(Post).FullName, _ => { saves++; });
        switch (operation)
        {
            case "detach": relation.Detach(1); break;
            case "update": relation.UpdateExistingPivot(1, new Dictionary<string, object?> { ["active"] = 0 }); break;
            case "toggle": relation.Toggle(new[] { 1, 3 }); break;
            case "sync-update": relation.SyncRecords([new(1, new Dictionary<string, object?> { ["active"] = 0 }), new(2)]); break;
            case "sync-detach": relation.Sync(new[] { 2 }); break;
        }
        Assert.Equal(1, saves);
        Assert.Equal(After, Model.Find<Post>(db, 1)!["updated_at"]);
        Assert.Equal(After, Model.Find<Tag>(db, 2)!["updated_at"]);
        Assert.Equal(operation is "update" or "sync-update" ? After : Before, Model.Find<Tag>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void RelatedIdsAndTouchHonorPivotFiltersRatherThanRelatedReadFilters()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var relation = post.BelongsToMany<Tag>(db, "post_tag", "post_id", "tag_id");
        relation.AttachMany(new[] { 1, 2 }, touch: false);
        relation.Attach(3, new Dictionary<string, object?> { ["active"] = 0 }, touch: false);
        relation.WherePivot("active", 1).Where("tags.name", "Missing");
        Assert.Equal(new object?[] { 1L, 2L }, relation.AllRelatedIds());
        Assert.Equal(2, relation.Touch());
        Assert.Equal(After, Model.Find<Tag>(db, 1)!["updated_at"]);
        Assert.Equal(Before, Model.Find<Tag>(db, 3)!["updated_at"]);
    }

    [Fact]
    public void NamedFactoriesAndExplicitInverseNamesControlTouchDetection()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        post.SetTouchedRelations(["labels"]);
        var relation = Assert.IsType<BelongsToManyRelation<Tag>>(post.Relationship("labels", db));
        Assert.Equal("labels", relation.RelationName);
        relation.Attach(1);
        Assert.Equal(Before, Model.Find<Post>(db, 1)!["updated_at"]); // Only the related side is configured.
        Assert.Equal(After, Model.Find<Tag>(db, 1)!["updated_at"]);
        var named = post.BelongsToMany<TouchingTag>(db, "post_tag", "post_id", "tag_id").Named("other", "missingInverse");
        var clone = named.Clone();
        named.Named("changed", "posts");
        Assert.Equal("other", clone.RelationName);
        Assert.Equal("missingInverse", clone.InverseRelationName);
        clone.Attach(2);
        Assert.Equal(Before, Model.Find<Tag>(db, 2)!["updated_at"]);
        Assert.Equal(Before, Model.Find<Post>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void ParentTouchSavesItsOwnDirtyAttributesAndSharesTheMutationTransaction()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        post["name"] = "Dirty parent";
        using (var transaction = db.BeginTransaction())
        {
            post.BelongsToMany<TouchingTag>(db, "post_tag", "post_id", "tag_id", transaction: transaction).Attach(1);
            Assert.Equal("Dirty parent", Model.Find<Post>(db, 1, transaction)!["name"]);
            Assert.Equal(After, Model.Find<Tag>(db, 1, transaction)!["updated_at"]);
            transaction.Rollback();
        }
        Assert.Equal("Post", Model.Find<Post>(db, 1)!["name"]);
        Assert.Equal(Before, Model.Find<Tag>(db, 1)!["updated_at"]);
        Assert.Equal(0, new SqliteQueryBuilder("post_tag").Count(db));
    }

    [Fact]
    public void PolymorphicMutationsTouchOnlyTheirOwnDiscriminatorMembership()
    {
        using var db = OpenDatabase();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE taggables (taggable_id INTEGER, tag_id INTEGER, taggable_type TEXT);
            INSERT INTO taggables VALUES (1,2,'other');
            """;
        command.ExecuteNonQuery();
        var post = Model.Find<Post>(db, 1)!;
        post.SetTouchedRelations(["labels"]);
        var relation = post.MorphToMany<Tag>(db, "taggable", table: "taggables",
            foreignPivotKey: "taggable_id", relatedPivotKey: "tag_id").Named("labels");
        Assert.Equal(post.MorphClass, relation.MorphClass);
        relation.Attach(1);
        Assert.Equal(new object?[] { 1L }, relation.AllRelatedIds());
        Assert.Equal(After, Model.Find<Tag>(db, 1)!["updated_at"]);
        Assert.Equal(Before, Model.Find<Tag>(db, 2)!["updated_at"]);
    }

    [Fact]
    public void EmptyDetachAndToggleCollectionsDoNotTouchButDirectMissingDetachDoes()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var relation = post.BelongsToMany<TouchingTag>(db, "post_tag", "post_id", "tag_id");
        Assert.Equal(0, relation.DetachMany(Array.Empty<int>()));
        relation.Toggle(Array.Empty<int>());
        Assert.Equal(Before, Model.Find<Post>(db, 1)!["updated_at"]);
        Assert.Equal(0, relation.Detach(99));
        Assert.Equal(After, Model.Find<Post>(db, 1)!["updated_at"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE posts (id INTEGER PRIMARY KEY, name TEXT, created_at TEXT, updated_at TEXT);
            CREATE TABLE tags (id INTEGER PRIMARY KEY, name TEXT, created_at TEXT, updated_at TEXT);
            CREATE TABLE post_tag (post_id INTEGER, tag_id INTEGER, active INTEGER DEFAULT 1, PRIMARY KEY(post_id,tag_id));
            INSERT INTO posts VALUES (1,'Post','2020-01-01 00:00:00','2020-01-01 00:00:00'),
                (2,'Second','2020-01-01 00:00:00','2020-01-01 00:00:00');
            INSERT INTO tags VALUES (1,'First','2020-01-01 00:00:00','2020-01-01 00:00:00'),
                (2,'Second','2020-01-01 00:00:00','2020-01-01 00:00:00'),(3,'Third','2020-01-01 00:00:00','2020-01-01 00:00:00');
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
