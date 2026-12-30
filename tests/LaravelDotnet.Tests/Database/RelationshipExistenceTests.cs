using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// EloquentWhereHasTest callback/nested contracts and EloquentBuilder relationship count semantics.
public sealed class RelationshipExistenceTests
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

    [Fact]
    public void FiltersHasManyExistenceAndAbsenceInOneQuery()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        Assert.Equal(new object?[] { 1L, 2L }, Model.Query<User>(db).WhereHasMany<Post>().OrderBy("id").Get().Select(user => user.GetKey()));
        Assert.Equal(1, db.ReaderCount);
        Assert.Equal(new object?[] { 3L, 5L }, Model.Query<User>(db).WhereDoesntHaveMany<Post>().OrderBy("id").Get().Select(user => user.GetKey()));
        Assert.Equal(2, db.ReaderCount);
    }

    [Theory]
    [InlineData(">=", 2, new long[] { 1 })]
    [InlineData("=", 0, new long[] { 3, 5 })]
    [InlineData("!=", 1, new long[] { 1, 3, 5 })]
    [InlineData("=", 1, new long[] { 2 })]
    public void CountsMatchingRelatedRows(string comparison, long count, long[] expected)
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WhereHasMany<Post>(comparison: comparison, count: count).OrderBy("id").Get();
        Assert.Equal(expected, users.Select(user => (long)user.GetKey()!));
    }

    [Fact]
    public void GroupsCallbackOrConditionsInsideTheRelationshipCorrelation()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WhereHasMany<Post>(query =>
            query.QueryBuilder.Where("title", "absent").OrWhere("title", "World")).Get();
        Assert.Equal(2L, Assert.Single(users).GetKey());
        var withoutDraft = Model.Query<User>(db).WhereDoesntHaveMany<Post>(query => query.Where("published", 0)).OrderBy("id").Get();
        Assert.Equal(new object?[] { 2L, 3L, 5L }, withoutDraft.Select(user => user.GetKey()));
        Assert.Equal(new object?[] { 1L, 2L }, Model.Query<User>(db).WhereHasOne<Post>().OrderBy("id").Get().Select(user => user.GetKey()));
    }

    [Fact]
    public void PreservesParentAndRelatedSoftDeleteScopes()
    {
        using var db = OpenDatabase();
        var included = Model.Query<User>(db).WhereHasMany<Post>(query => query.WithTrashed()).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L, 3L }, included.Select(user => user.GetKey()));
        var alternatives = Model.Query<User>(db).Where("id", 1)
            .OrWhereHasMany<Post>(query => query.Where("published", 1)).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, alternatives.Select(user => user.GetKey()));
        var absentOrAlice = Model.Query<User>(db).Where("id", 1).OrWhereDoesntHaveMany<Post>().OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 3L, 5L }, absentOrAlice.Select(user => user.GetKey()));
    }

    [Fact]
    public void FiltersBelongsToAndSupportsCustomOwnerKeys()
    {
        using var db = OpenDatabase();
        Assert.Equal(new object?[] { 1L, 2L, 3L }, Model.Query<Post>(db).WhereHasBelongsTo<User>().OrderBy("id").Get().Select(post => post.GetKey()));
        Assert.Equal(new object?[] { 5L, 6L }, Model.Query<Post>(db).WhereDoesntHaveBelongsTo<User>().OrderBy("id").Get().Select(post => post.GetKey()));
        var bob = Model.Query<Post>(db).WhereHasBelongsTo<User>(query => query.Where("name", "Bob"), "user_code", "code").Get();
        Assert.Equal(3L, Assert.Single(bob).GetKey());
        var custom = Model.Query<User>(db).WhereHasMany<Post>(query => query.Where("title", "Hello"), "user_code", "code").Get();
        Assert.Equal(1L, Assert.Single(custom).GetKey());
    }

    [Fact]
    public void NestsRelationshipsAndIsolatesSiblingParameterBindings()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).Where("name", "Alice")
            .WhereHasMany<Post>(post => post.Where("published", 1)
                .WhereHasMany<Comment>(comment => comment.Where("body", "match")))
            .WhereHasMany<Post>(post => post.Where("title", "Draft")).Get();
        Assert.Equal(1L, Assert.Single(users).GetKey());
        var absent = Model.Query<User>(db).WhereHasMany<Post>(post =>
            post.WhereDoesntHaveMany<Comment>(comment => comment.Where("body", "match"))).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, absent.Select(user => user.GetKey()));
    }

    [Fact]
    public void AliasesNestedSelfRelationshipsAndQualifiesTheirScopes()
    {
        using var db = OpenDatabase();
        Execute(db, "INSERT INTO users VALUES (6,'Frank','u6',2,NULL)");
        var managers = Model.Query<User>(db).WhereHasMany<User>(foreignKey: "manager_id").OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, managers.Select(user => user.GetKey()));
        var grandparents = Model.Query<User>(db).WhereHasMany<User>(child =>
            child.WhereHasMany<User>(foreignKey: "manager_id"), foreignKey: "manager_id").Get();
        Assert.Equal(1L, Assert.Single(grandparents).GetKey());
        var boss = Model.Query<User>(db).WhereHasMany<User>(child => child.Where(child.Qualify("name"), "Bob"),
            foreignKey: "manager_id").Get();
        Assert.Equal(1L, Assert.Single(boss).GetKey());
        var workers = Model.Query<User>(db).WhereHasBelongsTo<User>(foreignKey: "manager_id").OrderBy("id").Get();
        Assert.Equal(new object?[] { 2L, 3L, 6L }, workers.Select(user => user.GetKey()));
    }

    [Fact]
    public void ImportsAllSubqueryBindingScopesWithoutRewritingQuotedText()
    {
        using var db = OpenDatabase();
        var related = new SqliteQueryBuilder("posts").SelectRaw("? as selected", "projection")
            .Join("users as owner", join => join.On("posts.user_id", "owner.id").Where("owner.name", "Alice"))
            .WhereColumn("posts.user_id", "users.id").WhereRaw("title != '@p0' and published = ?", 1)
            .GroupByRaw("posts.user_id + ?", 0).HavingRaw("count(*) > ?", 0)
            .OrderByRaw("case when ? then 0 else 1 end", true);
        var originalSql = related.ToSql();
        var absent = new SqliteQueryBuilder("posts").WhereColumn("posts.user_id", "users.id").Where("title", "missing");
        var query = new SqliteQueryBuilder("users").Where("users.name", "Alice").WhereExists(related).WhereNotExists(absent);
        var row = Assert.Single(query.Get(db));
        Assert.Equal(1L, row["id"]);
        Assert.Contains("'@p0'", query.ToSql());
        Assert.Equal(originalSql, related.ToSql());
        Assert.Equal(new object?[] { 1L, 2L }, new SqliteQueryBuilder("users").Where("id", 1).OrWhereExists(
            new SqliteQueryBuilder("posts").WhereColumn("posts.user_id", "users.id").Where("title", "World"))
            .OrderBy("id").Get(db).Select(user => user["id"]));
    }

    [Fact]
    public void PreservesCountCallbackLimitsOffsetsAndRawOrderBindings()
    {
        using var db = OpenDatabase();
        Assert.Empty(Model.Query<User>(db).WhereHasMany<Post>(post => post.Limit(0), comparison: ">=", count: 2).Get());
        Assert.Empty(Model.Query<User>(db).WhereHasMany<Post>(post => post.Offset(1), comparison: ">=", count: 2).Get());
        var users = Model.Query<User>(db).WhereHasMany<Post>(post =>
        {
            post.QueryBuilder.OrderByRaw("case when ? then 0 else 1 end", true);
            post.Limit(1);
        }, comparison: ">=", count: 2).Get();
        Assert.Equal(1L, Assert.Single(users).GetKey());
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        Execute(db, "CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, code TEXT, manager_id INTEGER, deleted_at TEXT); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, user_code TEXT, title TEXT, published INTEGER, deleted_at TEXT); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, post_id INTEGER, body TEXT); " +
            "INSERT INTO users VALUES (1,'Alice','u1',NULL,NULL),(2,'Bob','u2',1,NULL),(3,'Carol','u3',1,NULL)," +
            "(4,'Dan','u4',2,'2026-01-01'),(5,'Erin','u5',NULL,NULL); " +
            "INSERT INTO posts VALUES (1,1,'u1','Hello',1,NULL),(2,1,'u1','Draft',0,NULL),(3,2,'u2','World',1,NULL)," +
            "(4,3,'u3','Deleted',1,'2026-01-01'),(5,NULL,NULL,'Orphan',1,NULL),(6,4,'u4','Deleted owner',1,NULL); " +
            "INSERT INTO comments VALUES (1,1,'match'),(2,3,'different')");
        return db;
    }

    private static void Execute(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
