using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// QueriesRelationships::has/whereHas applied to BelongsToMany, MorphOneOrMany and MorphToMany;
// pinned integration relationship-filter, pivot-filter and polymorphic type-isolation contracts.
public sealed class PivotExistenceTests
{
    private sealed class User : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class Tag : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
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
    }

    [Fact]
    public void FiltersPivotExistenceAbsenceAndCountsWithoutLoadingRelatedModels()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var users = Model.Query<User>(db).WhereHasBelongsToMany<Tag>().OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, users.Select(user => user.GetKey()));
        Assert.Equal(1, db.ReaderCount);
        Assert.All(users, user => Assert.False(user.RelationLoaded("tags")));
        Assert.Equal(3L, Assert.Single(Model.Query<User>(db).WhereDoesntHaveBelongsToMany<Tag>().Get()).GetKey());
        Assert.Equal(1L, Assert.Single(Model.Query<User>(db).WhereHasBelongsToMany<Tag>(comparison: ">=", count: 2).Get()).GetKey());
        var included = Model.Query<User>(db).WhereHasBelongsToMany<Tag>(query => query.WithTrashed()).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L, 3L }, included.Select(user => user.GetKey()));
    }

    [Fact]
    public void KeepsPivotAndCorrelationConstraintsOutsideCallbackOrGroups()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WhereHasBelongsToMany<Tag>(query =>
        {
            query.WherePivot("flag", "never");
            query.QueryBuilder.OrWhere("tags.name", "One");
        }).Get();
        Assert.Equal(1L, Assert.Single(users).GetKey());
        var posts = Model.Query<Post>(db).WhereHasMorphToMany<Tag>("taggable", query =>
            query.QueryBuilder.Where("tags.name", "missing").OrWhere("tags.name", "One")).Get();
        Assert.Equal(1L, Assert.Single(posts).GetKey());
        Assert.Empty(Model.Query<Video>(db).WhereHasMorphToMany<Tag>("taggable", query =>
            query.QueryBuilder.Where("tags.name", "missing").OrWhere("tags.name", "One")).Get());
    }

    [Fact]
    public void SupportsCustomPivotTablesStringKeysAndParentOrAlternatives()
    {
        using var db = OpenDatabase();
        var custom = Model.Query<User>(db).WhereHasBelongsToMany<Tag>(query => query.Where("tags.name", "Two"),
            "memberships", "user_code", "tag_code", "code", "code").Get();
        Assert.Equal(2L, Assert.Single(custom).GetKey());
        var alternatives = Model.Query<User>(db).Where("id", 3)
            .OrWhereHasBelongsToMany<Tag>(query => query.Where("tags.name", "One")).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 3L }, alternatives.Select(user => user.GetKey()));
    }

    [Fact]
    public void ComposesNestedAndSiblingPivotFiltersWithIsolatedBindings()
    {
        using var db = OpenDatabase();
        var alice = Model.Query<User>(db).Where("name", "Alice")
            .WhereHasBelongsToMany<Tag>(query => query.Where("tags.name", "One"))
            .WhereHasBelongsToMany<Tag>(query => query.Where("tags.name", "Two")).Get();
        Assert.Equal(1L, Assert.Single(alice).GetKey());
        var nested = Model.Query<User>(db).WhereHasBelongsToMany<Tag>(tag =>
            tag.WhereHasMorphedByMany<Post>("taggable", post => post.Where("posts.title", "Post two"))).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, nested.Select(user => user.GetKey()));
    }

    [Fact]
    public void AliasesSelfReferentialPivotFiltersAndNestedRelations()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WhereHasBelongsToMany<User>(table: "friendships", foreignPivotKey: "source_id", relatedPivotKey: "target_id")
            .OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, users.Select(user => user.GetKey()));
        var nested = Model.Query<User>(db).WhereHasBelongsToMany<User>(friend =>
            friend.WhereHasBelongsToMany<User>(table: "friendships", foreignPivotKey: "source_id", relatedPivotKey: "target_id"),
            table: "friendships", foreignPivotKey: "source_id", relatedPivotKey: "target_id").Get();
        Assert.Equal(1L, Assert.Single(nested).GetKey());
        var bob = Model.Query<User>(db).WhereHasBelongsToMany<User>(friend => friend.Where(friend.Qualify("name"), "Bob"),
            table: "friendships", foreignPivotKey: "source_id", relatedPivotKey: "target_id").Get();
        Assert.Equal(1L, Assert.Single(bob).GetKey());
    }

    [Fact]
    public void FiltersPolymorphicChildrenByIdTypeAndSoftDeleteScope()
    {
        using var db = OpenDatabase();
        Assert.Equal(1L, Assert.Single(Model.Query<Post>(db).WhereHasMorphMany<Comment>("commentable").Get()).GetKey());
        Assert.Equal(1L, Assert.Single(Model.Query<Post>(db).WhereHasMorphOne<Comment>("commentable").Get()).GetKey());
        Assert.Equal(new object?[] { 2L, 3L }, Model.Query<Post>(db).WhereDoesntHaveMorphMany<Comment>("commentable").OrderBy("id").Get().Select(post => post.GetKey()));
        Assert.Equal(new object?[] { 1L, 2L }, Model.Query<Post>(db).WhereHasMorphMany<Comment>("commentable", query => query.WithTrashed())
            .OrderBy("id").Get().Select(post => post.GetKey()));
        Assert.Equal(1L, Assert.Single(Model.Query<Post>(db).WhereHasMorphMany<Comment>("commentable", count: 2).Get()).GetKey());
    }

    [Fact]
    public void FiltersForwardAndInversePolymorphicPivotsWithoutMixingTypes()
    {
        using var db = OpenDatabase();
        Assert.Equal(1L, Assert.Single(Model.Query<Post>(db).WhereHasMorphToMany<Tag>("taggable", query => query.Where("tags.name", "One")).Get()).GetKey());
        Assert.Equal(3L, Assert.Single(Model.Query<Post>(db).WhereDoesntHaveMorphToMany<Tag>("taggable").Get()).GetKey());
        Assert.Equal(2L, Assert.Single(Model.Query<Tag>(db).WhereHasMorphedByMany<Post>("taggable", query => query.Where("posts.title", "Post two")).Get()).GetKey());
        Assert.Equal(1L, Assert.Single(Model.Query<Tag>(db).WhereDoesntHaveMorphedByMany<Video>("taggable").Get()).GetKey());
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, code TEXT, deleted_at TEXT); " +
            "CREATE TABLE tags (id INTEGER PRIMARY KEY, name TEXT, code TEXT, deleted_at TEXT); " +
            "CREATE TABLE tag_user (user_id INTEGER, tag_id INTEGER, flag TEXT); " +
            "CREATE TABLE memberships (user_code TEXT, tag_code TEXT); " +
            "CREATE TABLE friendships (source_id INTEGER, target_id INTEGER); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, title TEXT); CREATE TABLE videos (id INTEGER PRIMARY KEY); " +
            "CREATE TABLE taggables (taggable_id INTEGER, taggable_type TEXT, tag_id INTEGER); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, commentable_id INTEGER, commentable_type TEXT, deleted_at TEXT); " +
            "INSERT INTO users VALUES (1,'Alice','u1',NULL),(2,'Bob','u2',NULL),(3,'Carol','u3',NULL),(4,'Deleted','u4','2026-01-01'); " +
            "INSERT INTO tags VALUES (1,'One','t1',NULL),(2,'Two','t2',NULL),(3,'Deleted','t3','2026-01-01'); " +
            "INSERT INTO tag_user VALUES (1,1,'yes'),(1,2,'no'),(2,2,'yes'),(3,3,'yes'),(4,1,'yes'); " +
            "INSERT INTO memberships VALUES ('u1','t1'),('u2','t2'); INSERT INTO friendships VALUES (1,2),(2,3),(3,4); " +
            "INSERT INTO posts VALUES (1,'Post one'),(2,'Post two'),(3,'Empty'); INSERT INTO videos VALUES (1),(2); " +
            "INSERT INTO taggables VALUES (1,'post',1),(2,'post',2),(1,'video',2); " +
            "INSERT INTO comments VALUES (1,1,'post',NULL),(2,1,'post',NULL),(3,1,'video',NULL),(4,2,'post','2026-01-01'),(5,2,'video',NULL)";
        command.ExecuteNonQuery();
        return db;
    }
}
