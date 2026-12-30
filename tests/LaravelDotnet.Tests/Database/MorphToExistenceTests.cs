using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// Integration/Database/EloquentWhereHasMorphTest: selected/mapped types, different constraints,
// owner keys, soft deletes, empty types, and grouped nullable-morph absence predicates.
public sealed class MorphToExistenceTests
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
    private sealed class Comment : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private static MorphMap Types() => new MorphMap().Register<Post>().Register<Video>();

    [Fact]
    public void FiltersSelectedTypesAndAllRegisteredTypesInOneQuery()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var comments = Model.Query<Comment>(db).WhereHasMorphTo<Post>("commentable", Types()).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, comments.Select(comment => comment.GetKey()));
        Assert.Equal(1, db.ReaderCount);
        var all = Model.Query<Comment>(db).WhereHasMorphTo("commentable", Types()).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L, 4L, 5L, 6L }, all.Select(comment => comment.GetKey()));
        Assert.Equal(2, db.ReaderCount);
        Assert.All(all, comment => Assert.False(comment.RelationLoaded("commentable")));
        var selected = Model.Query<Comment>(db).WhereHasMorphTo("commentable", Types(), discriminators: ["video"]).OrderBy("id").Get();
        Assert.Equal(new object?[] { 4L, 5L, 6L }, selected.Select(comment => comment.GetKey()));
    }

    [Fact]
    public void AppliesDifferentTypedConstraintsAndPreservesBindings()
    {
        using var db = OpenDatabase();
        var comments = Model.Query<Comment>(db).Where("title", "foo").WhereHasMorphTo("commentable", Types(), options =>
        {
            options.Constrain<Post>(post => post.Where("title", "foo"));
            options.Constrain<Video>(video => video.Where("title", "bar"));
        }).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 5L }, comments.Select(comment => comment.GetKey()));
        var restricted = new MorphMap().Register<Post>(configure: post => post.Where("title", "foo"))
            .Register<Video>(configure: video => video.Where("title", "bar"));
        Assert.Equal(new object?[] { 1L, 5L }, Model.Query<Comment>(db).WhereHasMorphTo("commentable", restricted)
            .OrderBy("id").Get().Select(comment => comment.GetKey()));
    }

    [Fact]
    public void SelectedTypeAbsenceKeepsOnlyThatType()
    {
        using var db = OpenDatabase();
        var comments = Model.Query<Comment>(db).WhereDoesntHaveMorphTo<Post>("commentable", Types(), post => post.Where("title", "foo"))
            .OrderBy("id").Get();
        Assert.Equal(new object?[] { 2L, 3L }, comments.Select(comment => comment.GetKey()));
        var countZero = Model.Query<Comment>(db).WhereHasMorphTo<Post>("commentable", Types(), comparison: "=", count: 0).Get();
        Assert.Equal(3L, Assert.Single(countZero).GetKey());
    }

    [Fact]
    public void AllTypeAbsenceIncludesNullTypesAndRemainsLogicallyGrouped()
    {
        using var db = OpenDatabase();
        var absent = Model.Query<Comment>(db).WhereDoesntHaveMorphTo("commentable", Types()).OrderBy("id").Get();
        Assert.Equal(new object?[] { 3L, 7L, 8L }, absent.Select(comment => comment.GetKey()));
        Assert.Empty(Model.Query<Comment>(db).Where("title", "!=", "foo").WhereDoesntHaveMorphTo("commentable", Types()).Get());
        Assert.Empty(Model.Query<Comment>(db).WhereDoesntHaveMorphTo("commentable", Types()).Where("title", "!=", "foo").Get());
        Assert.Equal(new object?[] { 3L, 7L, 8L }, Model.Query<Comment>(db)
            .WhereHasMorphTo("commentable", Types(), comparison: "=", count: 0).OrderBy("id").Get().Select(comment => comment.GetKey()));
    }

    [Fact]
    public void SupportsOrVariantsAndKeepsParentSoftDeleteScopes()
    {
        using var db = OpenDatabase();
        var alternatives = Model.Query<Comment>(db).Where("id", 4).OrWhereHasMorphTo<Post>("commentable", Types()).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L, 4L }, alternatives.Select(comment => comment.GetKey()));
        var negative = Model.Query<Comment>(db).Where("id", 1).OrWhereDoesntHaveMorphTo<Post>("commentable", Types(), post => post.Where("title", "foo"))
            .OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L, 3L }, negative.Select(comment => comment.GetKey()));
        Model.Find<Comment>(db, 7)!.Delete(db);
        var allNegative = Model.Query<Comment>(db).Where("id", 1).OrWhereDoesntHaveMorphTo("commentable", Types()).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 3L, 8L }, allNegative.Select(comment => comment.GetKey()));
    }

    [Fact]
    public void HonorsOwnerSoftDeleteControlsAndCustomOwnerKeys()
    {
        using var db = OpenDatabase();
        var withDeleted = Model.Query<Comment>(db).WhereHasMorphTo("commentable", Types(), options => options.WithTrashed()).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L, 3L, 4L, 5L, 6L }, withDeleted.Select(comment => comment.GetKey()));
        var typed = Model.Query<Comment>(db).WhereHasMorphTo<Post>("commentable", Types(), post => post.OnlyTrashed()).Get();
        Assert.Equal(3L, Assert.Single(typed).GetKey());
        var child = Model.Find<Comment>(db, 1)!;
        child["owner_type"] = "post";
        child["owner_code"] = "foo";
        child.Save(db);
        var custom = Model.Query<Comment>(db).WhereHasMorphTo<Post>("owner", Types(), typeColumn: "owner_type", idColumn: "owner_code", ownerKey: "slug").Get();
        Assert.Equal(1L, Assert.Single(custom).GetKey());
    }

    [Fact]
    public void EmptyTypeSelectionsHaveZeroCountSemantics()
    {
        using var db = OpenDatabase();
        Assert.Empty(Model.Query<Comment>(db).WhereHasMorphTo("commentable", Types(), discriminators: []).Get());
        Assert.Equal(8, Model.Query<Comment>(db).WhereDoesntHaveMorphTo("commentable", Types(), discriminators: []).Count());
        Assert.Empty(Model.Query<Comment>(db).WhereHasMorphTo("commentable", new MorphMap()).Get());
        Assert.Equal(8, Model.Query<Comment>(db).WhereDoesntHaveMorphTo("commentable", new MorphMap()).Count());
        Assert.Throws<InvalidOperationException>(() => Model.Query<Comment>(db)
            .WhereHasMorphTo("commentable", Types(), discriminators: ["unknown"]));
    }

    [Fact]
    public void AliasesSelfOwnersAndNestedMorphFilters()
    {
        using var db = OpenDatabase();
        var types = Types().Register<Comment>("comment");
        var child = Model.Find<Comment>(db, 8)!;
        child["commentable_type"] = "comment";
        child["commentable_id"] = 1;
        child.Save(db);
        var direct = Model.Query<Comment>(db).WhereHasMorphTo<Comment>("commentable", types,
            owner => owner.Where(owner.Qualify("title"), "foo")).Get();
        Assert.Equal(8L, Assert.Single(direct).GetKey());
        var nested = Model.Query<Comment>(db).WhereHasMorphTo<Comment>("commentable", types,
            owner => owner.WhereHasMorphTo<Post>("commentable", types, post => post.Where("title", "foo"))).Get();
        Assert.Equal(8L, Assert.Single(nested).GetKey());
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE posts (id INTEGER PRIMARY KEY, title TEXT, slug TEXT, deleted_at TEXT); " +
            "CREATE TABLE videos (id INTEGER PRIMARY KEY, title TEXT); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, title TEXT, commentable_id INTEGER, commentable_type TEXT, " +
            "owner_code TEXT, owner_type TEXT, deleted_at TEXT); " +
            "INSERT INTO posts VALUES (1,'foo','foo',NULL),(2,'bar','bar',NULL),(3,'baz','baz','2026-01-01'); " +
            "INSERT INTO videos VALUES (1,'foo'),(2,'bar'),(3,'baz'); " +
            "INSERT INTO comments (id,title,commentable_id,commentable_type) VALUES " +
            "(1,'foo',1,'post'),(2,'foo',2,'post'),(3,'foo',3,'post'),(4,'foo',1,'video'),(5,'foo',2,'video'),(6,'foo',3,'video')," +
            "(7,'foo',NULL,NULL),(8,'foo',NULL,NULL)";
        command.ExecuteNonQuery();
        return db;
    }
}
