using LaravelDotnet.Database;
using Xunit;
using Microsoft.Data.Sqlite;

namespace LaravelDotnet.Tests.Database;

// DatabaseQueryBuilderTest::testJoinSub/testLeftJoinSub/testRightJoinSub/testCrossJoinSubs.
public sealed class SubqueryJoinTests
{
    [Fact]
    public void InnerJoinMatchesGroupedSubqueryAndReturnsSelectedAggregate()
    {
        using var db = OpenDatabase();
        var latest = new SqliteQueryBuilder("posts").Select("user_id").SelectRaw("max(id) as latest_id").GroupBy("user_id");
        var query = new SqliteQueryBuilder("users").JoinSub(latest, "latest", "users.id", "latest.user_id")
            .Select("users.name", "latest.latest_id").OrderBy("users.id");
        var rows = query.Get(db);
        Assert.Equal(new object?[] { "Taylor", "Adam" }, rows.Select(row => row["name"]));
        Assert.Equal(new object?[] { 2L, 3L }, rows.Select(row => row["latest_id"]));
        Assert.Equal(2, query.Count(db));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OuterJoinRetainsUnmatchedRows(bool right)
    {
        using var db = OpenDatabase();
        SqliteQueryBuilder query;
        if (right)
        {
            var users = new SqliteQueryBuilder("users");
            query = new SqliteQueryBuilder("posts").RightJoinSub(users, "members", "posts.user_id", "members.id")
                .Select("members.id", "posts.id as post_id").Where("members.id", 3);
        }
        else
        {
            var posts = new SqliteQueryBuilder("posts").Where("active", 1);
            query = new SqliteQueryBuilder("users").LeftJoinSub(posts, "published", "users.id", "published.user_id")
                .Select("users.id", "published.id as post_id").Where("users.id", 3);
        }
        var row = Assert.Single(query.Get(db));
        Assert.Equal(3L, row["id"]);
        Assert.Null(row["post_id"]);
    }

    [Fact]
    public void CrossJoinUsesParameterizedSubqueryAndCallerProjection()
    {
        using var db = OpenDatabase();
        var total = new SqliteQueryBuilder("posts").SelectRaw("count(*) + ? as total", 7).Where("active", 1);
        var rows = new SqliteQueryBuilder("users").CrossJoinSub(total, "summary").Select("users.id", "summary.total").Get(db);
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.Equal(9L, row["total"]));
    }

    [Fact]
    public void SubqueryAndOnClauseParametersDoNotCollideWithOuterOrOtherJoinBindings()
    {
        using var db = OpenDatabase();
        var first = new SqliteQueryBuilder("posts").Where("active", 1).Select("user_id", "score");
        var second = new SqliteQueryBuilder("posts").Where("active", 0).Select("user_id", "score");
        var query = new SqliteQueryBuilder("users").Where("users.name", "Taylor")
            .JoinSub(first, "active", join => join.On("users.id", "active.user_id").Where("active.score", ">", 5))
            .JoinSub(second, "inactive", join => join.On("users.id", "inactive.user_id").Where("inactive.score", 20))
            .Select("users.id", "active.score as active_score", "inactive.score as inactive_score");
        var row = Assert.Single(query.Get(db));
        Assert.Equal(10L, row["active_score"]);
        Assert.Equal(20L, row["inactive_score"]);
    }

    [Fact]
    public void ProjectionGroupingHavingAndOrderingBindingsAreImported()
    {
        using var db = OpenDatabase();
        var aggregate = new SqliteQueryBuilder("posts").Select("user_id").SelectRaw("max(score + ?) as adjusted", 100)
            .Where("active", 1).GroupByRaw("user_id + ?", 0).HavingRaw("sum(score) > ?", 5).OrderByRaw("max(score + ?) desc", 7);
        var query = new SqliteQueryBuilder("users").JoinSub(aggregate, "totals", "users.id", "totals.user_id")
            .Select("users.id", "totals.adjusted");
        var row = Assert.Single(query.Get(db));
        Assert.Equal(1L, row["id"]);
        Assert.Equal(110L, row["adjusted"]);
    }

    [Fact]
    public void NestedJoinsKeepAllBindingScopesAndSnapshotSubqueryState()
    {
        using var db = OpenDatabase();
        var matching = new SqliteQueryBuilder("posts").Where("active", 1).Where("score", ">", 5).Select("user_id");
        var nested = new SqliteQueryBuilder("users").JoinSub(matching, "matching", "users.id", "matching.user_id")
            .Select("users.id").Where("users.name", "Taylor");
        var outer = new SqliteQueryBuilder("users").JoinSub(nested, "qualified", "users.id", "qualified.id")
            .Select("users.id");
        matching.Where("score", ">", 999);
        nested.Where("users.id", 999);
        Assert.Equal(1L, Assert.Single(outer.Get(db))["id"]);
        var clone = outer.Clone().Where("users.id", 2);
        Assert.Empty(clone.Get(db));
        Assert.Single(outer.Get(db));
    }

    [Fact]
    public void JoinImportPreservesQuotedParameterTokensAndComments()
    {
        using var db = OpenDatabase();
        var inner = new SqliteQueryBuilder("posts").Select("user_id").SelectRaw("'@p0' as token /* @p0 */").Where("id", 1);
        var row = Assert.Single(new SqliteQueryBuilder("users").JoinSub(inner, "joined", "users.id", "joined.user_id")
            .Select("joined.token").Get(db));
        Assert.Equal("@p0", row["token"]);
    }

    [Fact]
    public void JoinedWritesAndCallerTransactionsUseTheDerivedTable()
    {
        using var db = OpenDatabase();
        var eligible = new SqliteQueryBuilder("posts").Select("user_id").Where("score", ">", 15);
        var query = new SqliteQueryBuilder("users").JoinSub(eligible, "eligible", "users.id", "eligible.user_id");
        using (var transaction = db.BeginTransaction())
        {
            Assert.Equal(1, query.Update(db, new Dictionary<string, object?> { ["name"] = "Changed" }, transaction));
            Assert.Equal("Changed", new SqliteQueryBuilder("users").Where("id", 1).First(db, transaction: transaction)!["name"]);
            transaction.Rollback();
        }
        Assert.Equal("Taylor", new SqliteQueryBuilder("users").Where("id", 1).First(db)!["name"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT);
            CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, score INTEGER, active INTEGER);
            INSERT INTO users VALUES (1,'Taylor'),(2,'Adam'),(3,'Missing');
            INSERT INTO posts VALUES (1,1,10,1),(2,1,20,0),(3,2,5,1);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
