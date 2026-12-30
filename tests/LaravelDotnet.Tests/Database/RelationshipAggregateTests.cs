using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// Integration/Database/EloquentWithCountTest::testItBasic, testGlobalScopes,
// testWithExists and testSortingScopes, plus relationship aggregate/query-cast contracts.
public sealed class RelationshipAggregateTests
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
    public void ProjectsCountsAndBooleanExistenceWithoutLoadingRelations()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var users = Model.Query<User>(db).WithCount<Post>("posts").WithExists<Post>("posts").OrderBy("id").Get();
        Assert.Equal(1, db.ReaderCount);
        Assert.Equal(new object?[] { 2L, 1L, 0L }, users.Select(user => user["posts_count"]));
        Assert.Equal(new object?[] { true, true, false }, users.Select(user => user["posts_exists"]));
        Assert.All(users, user =>
        {
            Assert.False(user.RelationLoaded("posts"));
            Assert.True(user.IsClean());
        });
        Assert.Equal(1L, users[0].GetAttributes()["posts_exists"]);
        Assert.Equal(true, users[0].GetOriginal("posts_exists"));
        users[0]["posts_exists"] = true;
        Assert.True(users[0].IsClean("posts_exists"));
        Assert.Contains("\"posts_exists\":true", users[0].ToJson());
    }

    [Fact]
    public void ProjectsNumericAggregatesAndRetainsNullForEmptySets()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WithSum<Post>("posts", "score").WithAvg<Post>("posts", "score")
            .WithMin<Post>("posts", "score").WithMax<Post>("posts", "score").OrderBy("id").Get();
        Assert.Equal(30L, users[0]["posts_sum_score"]);
        Assert.Equal(15d, users[0]["posts_avg_score"]);
        Assert.Equal(10L, users[0]["posts_min_score"]);
        Assert.Equal(20L, users[0]["posts_max_score"]);
        Assert.Equal(5L, users[1]["posts_sum_score"]);
        Assert.Null(users[2]["posts_sum_score"]);
        Assert.Null(users[2]["posts_avg_score"]);
        Assert.Null(users[2]["posts_min_score"]);
        Assert.Null(users[2]["posts_max_score"]);
    }

    [Fact]
    public void AppliesConstraintsCustomAliasesAndRelatedScopes()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WithCount<Post>("allPosts", post => post.WithTrashed())
            .WithCount<Post>("publishedPosts", post => post.Where("published", 1), alias: "approved_total")
            .WithExists<Post>("drafts", post => post.Where("published", 0), alias: "has_drafts").OrderBy("id").Get();
        Assert.Equal(3L, users[0]["all_posts_count"]);
        Assert.Equal(1L, users[0]["approved_total"]);
        Assert.Equal(true, users[0]["has_drafts"]);
        Assert.Equal(false, users[1]["has_drafts"]);
    }

    [Fact]
    public void SupportsCustomStringKeysNestedConstraintsAndIsolatedBindings()
    {
        using var db = OpenDatabase();
        var query = Model.Query<User>(db).Where("name", "Alice").WithCount<Post>("posts",
            post => post.Where("published", 1).WhereHasMany<Comment>(comment => comment.Where("body", "match")),
            "user_code", "code");
        query.QueryBuilder.SelectRaw("? as marker", "outer select");
        var user = Assert.Single(query.Get());
        Assert.Equal(1L, user["posts_count"]);
        Assert.Equal("outer select", user["marker"]);
        Assert.Equal("Alice", user["name"]);
    }

    [Fact]
    public void AliasesSelfAggregatesAndDiscardsRelatedOrdering()
    {
        using var db = OpenDatabase();
        var query = Model.Query<User>(db).WithCount<User>("reports", report =>
            report.QueryBuilder.OrderByRaw("case when ? then 0 else 1 end", true), foreignKey: "manager_id")
            .WithExists<User>("reports", foreignKey: "manager_id");
        Assert.DoesNotContain("case when", query.QueryBuilder.ToSql());
        var users = query.OrderBy("id").Get();
        Assert.Equal(new object?[] { 2L, 0L, 0L }, users.Select(user => user["reports_count"]));
        Assert.Equal(new object?[] { true, false, false }, users.Select(user => user["reports_exists"]));
    }

    [Fact]
    public void PreservesCustomParentSelectionsAndPaginationBindings()
    {
        using var db = OpenDatabase();
        var query = Model.Query<User>(db);
        query.QueryBuilder.Select("users.id", "users.name");
        query.WithCount<Post>("posts", post => post.Where("published", 1)).OrderBy("posts_count", "desc").OrderBy("id");
        var page = query.Paginate(1, 2);
        Assert.Equal(3, page.Total);
        var user = Assert.Single(page.Items);
        Assert.Equal(2L, user.GetKey());
        Assert.Equal(1L, user["posts_count"]);
        Assert.False(user.GetAttributes().ContainsKey("code"));
        var grouped = Model.Query<User>(db).WithCount<Post>("posts", post => post.Where("published", 1));
        grouped.QueryBuilder.GroupBy("users.id").Having("posts_count", ">", 0);
        Assert.Equal(2, grouped.Paginate(1).Total);
    }

    [Fact]
    public void SupportsSelectSubWithIndependentProjectionBindings()
    {
        using var db = OpenDatabase();
        var posts = new SqliteQueryBuilder("posts").SelectRaw("count(*)").WhereColumn("posts.user_id", "users.id")
            .Where("published", 1).WhereNull("deleted_at");
        var query = new SqliteQueryBuilder("users").Select("id").SelectSub(posts, "published_count").Where("id", ">", 0).OrderBy("id");
        Assert.Equal(3, query.GetCountForPagination(db));
        Assert.Equal(new object?[] { 1L, 1L, 0L }, query.Get(db).Select(row => row["published_count"]));
    }

    [Fact]
    public void AppliesQueryTimeCastsWithoutChangingRawAttributes()
    {
        using var db = OpenDatabase();
        var query = Model.Query<User>(db).WithCasts(new Dictionary<string, string>
            { ["last_seen"] = "datetime", ["number"] = "integer", ["flag"] = "bool" });
        query.QueryBuilder.Select("users.*").SelectRaw("? as last_seen, ? as number, ? as flag", "2026-01-02 03:04:05", "12", "0");
        var user = query.First()!;
        Assert.IsType<DateTimeOffset>(user["last_seen"]);
        Assert.Equal(12L, user["number"]);
        Assert.Equal(false, user["flag"]);
        Assert.Equal("12", user.GetAttributes()["number"]);
        Assert.Equal(12L, user.GetOriginal("number"));
        user["number"] = 12;
        Assert.True(user.IsClean("number"));
        user.MergeCasts(new Dictionary<string, string> { ["number"] = "string" });
        Assert.Equal("12", user["number"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, code TEXT, manager_id INTEGER, deleted_at TEXT); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, user_code TEXT, score INTEGER, published INTEGER, deleted_at TEXT); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, post_id INTEGER, body TEXT); " +
            "INSERT INTO users VALUES (1,'Alice','u1',NULL,NULL),(2,'Bob','u2',1,NULL),(3,'Carol','u3',1,NULL); " +
            "INSERT INTO posts VALUES (1,1,'u1',10,1,NULL),(2,1,'u1',20,0,NULL),(3,1,'u1',999,1,'2026-01-01'),(4,2,'u2',5,1,NULL); " +
            "INSERT INTO comments VALUES (1,1,'match')";
        command.ExecuteNonQuery();
        return db;
    }
}
