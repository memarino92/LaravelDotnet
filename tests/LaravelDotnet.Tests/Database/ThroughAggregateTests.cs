using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// QueriesRelationships::withAggregate composed with HasOneOrManyThrough existence joins;
// pinned through integration custom-key/scope and WithCount/WithExists contracts.
public sealed class ThroughAggregateTests
{
    private sealed class Country : Model { public override bool Timestamps => false; }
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
    private sealed class Node : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }

    [Fact]
    public void ProjectsThroughCountsExistenceAndSumsInOneQuery()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var countries = Model.Query<Country>(db).WithThroughCount<Post, User>("posts")
            .WithThroughExists<Post, User>("posts").WithThroughAggregate<Post, User>("posts", "score", "sum").OrderBy("id").Get();
        Assert.Equal(1, db.ReaderCount);
        Assert.Equal(new object?[] { 2L, 1L, 0L, 0L }, countries.Select(country => country["posts_count"]));
        Assert.Equal(new object?[] { true, true, false, false }, countries.Select(country => country["posts_exists"]));
        Assert.Equal(new object?[] { 30L, 5L, null, null }, countries.Select(country => country["posts_sum_score"]));
        Assert.All(countries, country =>
        {
            Assert.False(country.RelationLoaded("posts"));
            Assert.True(country.IsClean());
        });
        Assert.Contains("\"posts_exists\":true", countries[0].ToJson());
    }

    [Fact]
    public void KeepsIntermediateAndRelatedScopeOverridesIndependent()
    {
        using var db = OpenDatabase();
        var country = Model.Query<Country>(db)
            .WithThroughAggregate<Post, User>("includingParents", "score", "sum", query => query.WithTrashedParents())
            .WithThroughAggregate<Post, User>("includingPosts", "score", "sum", query => query.WithTrashed())
            .WithThroughAggregate<Post, User>("allPosts", "score", "sum", query => { query.WithTrashedParents(); query.WithTrashed(); })
            .Find(1)!;
        Assert.Equal(130L, country["including_parents_sum_score"]);
        Assert.Equal(930L, country["including_posts_sum_score"]);
        Assert.Equal(1030L, country["all_posts_sum_score"]);
        var onlyDeleted = Model.Query<Country>(db).WithThroughCount<Post, User>("deletedPosts", query => query.OnlyTrashed()).Find(1)!;
        Assert.Equal(1L, onlyDeleted["deleted_posts_count"]);
    }

    [Fact]
    public void SupportsCustomStringKeysNestedFiltersAndRawExpressions()
    {
        using var db = OpenDatabase();
        var country = Model.Query<Country>(db).Where("code", "us")
            .WithThroughCount<Post, User>("matching", query => query.WhereHasMany<Comment>(comment => comment.Where("body", "match")),
                "country_code", "author_code", "code", "code")
            .WithThroughAggregate<Post, User>("posts", new SqlExpression("posts.score * 2"), "sum",
                firstKey: "country_code", secondKey: "author_code", localKey: "code", secondLocalKey: "code", alias: "doubled").First()!;
        Assert.Equal(1L, country["matching_count"]);
        Assert.Equal(60L, country["doubled"]);
    }

    [Fact]
    public void ProjectsOtherNumericFunctionsAndGroupsCallbackAlternatives()
    {
        using var db = OpenDatabase();
        var countries = Model.Query<Country>(db).WithThroughAggregate<Post, User>("posts", "score", "avg")
            .WithThroughAggregate<Post, User>("posts", "score", "min").WithThroughAggregate<Post, User>("posts", "score", "max")
            .WithThroughCount<Post, User>("selected", query => query.QueryBuilder.Where("posts.score", 10).OrWhere("posts.score", 20))
            .OrderBy("id").Get();
        Assert.Equal(15d, countries[0]["posts_avg_score"]);
        Assert.Equal(10L, countries[0]["posts_min_score"]);
        Assert.Equal(20L, countries[0]["posts_max_score"]);
        Assert.Equal(new object?[] { 2L, 0L, 0L, 0L }, countries.Select(country => country["selected_count"]));
    }

    [Fact]
    public void PreservesProjectionBindingsAndOrderingAliasesDuringPagination()
    {
        using var db = OpenDatabase();
        var query = Model.Query<Country>(db);
        query.QueryBuilder.Select("countries.id");
        var page = query.WithThroughCount<Post, User>("posts", post => post.Where("score", ">", 0))
            .OrderBy("posts_count", "desc").OrderBy("id").Paginate(1, 2);
        Assert.Equal(4, page.Total);
        var country = Assert.Single(page.Items);
        Assert.Equal(2L, country.GetKey());
        Assert.Equal(1L, country["posts_count"]);
    }

    [Fact]
    public void AliasesRelatedAndIntermediateTablesInSelfThroughAggregates()
    {
        using var db = OpenDatabase();
        var nodes = Model.Query<Node>(db).WithThroughCount<Node, Node>("grandchildren", firstKey: "parent_id", secondKey: "parent_id")
            .WithThroughAggregate<Node, Node>("grandchildren", "value", "sum", firstKey: "parent_id", secondKey: "parent_id")
            .OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 1L, 0L, 0L }, nodes.Select(node => node["grandchildren_count"]));
        Assert.Equal(new object?[] { 20L, 30L, null, null }, nodes.Select(node => node["grandchildren_sum_value"]));
        var included = Model.Query<Node>(db).WithThroughAggregate<Node, Node>("grandchildren", "value", "sum", query => query.WithTrashed(),
            firstKey: "parent_id", secondKey: "parent_id").Find(2)!;
        Assert.Equal(70L, included["grandchildren_sum_value"]);
    }

    [Fact]
    public void ReadsAggregateChangesInsideCallerOwnedTransactions()
    {
        using var db = OpenDatabase();
        using (var transaction = db.BeginTransaction())
        {
            Model.Find<User>(db, 1, transaction)!.Delete(db, transaction);
            var country = Model.Query<Country>(db, transaction).WithThroughCount<Post, User>("posts").Find(1)!;
            Assert.Equal(0L, country["posts_count"]);
            transaction.Rollback();
        }
        Assert.Equal(2L, Model.Query<Country>(db).WithThroughCount<Post, User>("posts").Find(1)!["posts_count"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE countries (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE users (id INTEGER PRIMARY KEY, country_id INTEGER, country_code TEXT, code TEXT, deleted_at TEXT); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, author_code TEXT, score INTEGER, deleted_at TEXT); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, post_id INTEGER, body TEXT); " +
            "CREATE TABLE nodes (id INTEGER PRIMARY KEY, parent_id INTEGER, value INTEGER, deleted_at TEXT); " +
            "INSERT INTO countries VALUES (1,'us'),(2,'ca'),(3,'mx'),(4,'empty'); " +
            "INSERT INTO users VALUES (1,1,'us','u1',NULL),(2,2,'ca','u2',NULL),(3,1,'us','u3','2026-01-01'),(4,3,'mx','u4',NULL); " +
            "INSERT INTO posts VALUES (1,1,'u1',10,NULL),(2,1,'u1',20,NULL),(3,2,'u2',5,NULL),(4,3,'u3',100,NULL)," +
            "(5,1,'u1',900,'2026-01-01'),(6,4,'u4',500,'2026-01-01'); INSERT INTO comments VALUES (1,1,'match'); " +
            "INSERT INTO nodes VALUES (1,NULL,0,NULL),(2,1,10,NULL),(3,2,20,NULL),(4,3,30,NULL),(5,3,40,'2026-01-01')";
        command.ExecuteNonQuery();
        return db;
    }
}
