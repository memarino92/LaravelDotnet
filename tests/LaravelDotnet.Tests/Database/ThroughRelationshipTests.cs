using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentHasManyThroughIntegrationTest and DatabaseEloquentHasOneThroughIntegrationTest:
// default/custom keys, selected attributes, eager loading, and intermediate soft-delete contracts.
public sealed class ThroughRelationshipTests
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

    [Fact]
    public void RetrievesRelatedModelsThroughAnIntermediateWithConventionalKeys()
    {
        using var db = OpenDatabase();
        var country = Model.Find<Country>(db, 1)!;
        var relation = country.HasManyThrough<Post, User>(db);
        Assert.Equal("country_id", relation.FirstKey);
        Assert.Equal("user_id", relation.SecondKey);
        Assert.Equal("id", relation.LocalKey);
        Assert.Equal("id", relation.SecondLocalKey);
        var posts = relation.OrderBy("posts.id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, posts.Select(post => post.GetKey()));
        Assert.Equal("A title", posts[0]["title"]);
        Assert.Equal(1L, posts[0]["laravel_through_key"]);
        Assert.Equal(2, country.HasManyThrough<Post, User>(db).Count());
        Assert.True(country.HasManyThrough<Post, User>(db).Exists());
        Assert.Equal(2L, country.HasManyThrough<Post, User>(db).Find(2)!.GetKey());
        Assert.Null(country.HasManyThrough<Post, User>(db).Find(3));
        Assert.Empty(new Country().HasManyThrough<Post, User>(db).Get());
    }

    [Fact]
    public void SupportsCustomIntermediateAndLocalKeysAndSelectedColumns()
    {
        using var db = OpenDatabase();
        var country = Model.Find<Country>(db, 1)!;
        var relation = country.HasManyThrough<Post, User>(db, "country_code", "author_code", "code", "code");
        Assert.Equal(2, relation.Count());
        relation.QueryBuilder.Select("posts.title");
        var post = relation.First()!;
        Assert.Equal(new[] { "laravel_through_key", "title" }, post.GetAttributes().Keys.Order().ToArray());
        Assert.Equal("us", post["laravel_through_key"]);
        var eager = Model.Query<Country>(db).WithHasManyThrough<Post, User>("posts", "country_code", "author_code", "code", "code",
            configure: query => query.QueryBuilder.Select("posts.title")).Find(1)!;
        Assert.Equal(2, Assert.IsType<Post[]>(eager.GetRelation("posts")).Length);
        Assert.All(Assert.IsType<Post[]>(eager.GetRelation("posts")), model => Assert.Equal("us", model["laravel_through_key"]));
    }

    [Fact]
    public void BatchesEagerLoadingAndAppliesPerParentLimits()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var countries = Model.Query<Country>(db).OrderBy("id").WithHasManyThrough<Post, User>("posts",
            configure: query => query.OrderBy("posts.id", "desc").Limit(1)).Get();
        Assert.Equal(2, db.ReaderCount);
        Assert.Equal(2L, Assert.Single(Assert.IsType<Post[]>(countries[0].GetRelation("posts"))).GetKey());
        Assert.Equal(3L, Assert.Single(Assert.IsType<Post[]>(countries[1].GetRelation("posts"))).GetKey());
        Assert.Empty(Assert.IsType<Post[]>(countries[2].GetRelation("posts")));
    }

    [Fact]
    public void ControlsRelatedAndIntermediateSoftDeletesIndependently()
    {
        using var db = OpenDatabase();
        var country = Model.Find<Country>(db, 1)!;
        var relation = country.HasManyThrough<Post, User>(db);
        Assert.Equal(2, relation.Count());
        Assert.Equal(3, relation.WithTrashedParents().Count());
        Assert.Equal(2, relation.WithTrashedParents(false).Count());
        Assert.Equal(3, relation.WithTrashed().Count());
        relation.WithTrashedParents();
        Assert.Equal(4, relation.Count());
        Assert.Equal(1, relation.OnlyTrashed().Count());
        var eager = Model.Query<Country>(db).WithHasManyThrough<Post, User>("posts", configure: query =>
        {
            query.WithTrashedParents();
            query.WithTrashed();
        }).Find(1)!;
        Assert.Equal(4, Assert.IsType<Post[]>(eager.GetRelation("posts")).Length);
    }

    [Fact]
    public void HasOneThroughReturnsOneMatchOrAnUnsavedDefault()
    {
        using var db = OpenDatabase();
        var country = Model.Find<Country>(db, 1)!;
        Assert.Equal("A title", country.HasOneThrough<Post, User>(db).GetResults()!["title"]);
        var missing = Model.Find<Country>(db, 3)!;
        Assert.Null(missing.HasOneThrough<Post, User>(db).GetResults());
        var fallback = missing.HasOneThrough<Post, User>(db).WithDefault((post, parent) =>
        { Assert.Same(missing, parent); post["title"] = "Default"; }).GetResults()!;
        Assert.False(fallback.Exists);
        Assert.Equal("Default", fallback["title"]);
        Assert.Null(fallback["user_id"]);
        var countries = Model.Query<Country>(db).OrderBy("id").WithHasOneThrough<Post, User>("post",
            configure: query => query.OrderBy("posts.id", "desc"),
            defaultModel: ModelDefault<Post>.WithAttributes(new Dictionary<string, object?> { ["title"] = "Default" })).Get();
        Assert.Equal(2L, Assert.IsType<Post>(countries[0].GetRelation("post")).GetKey());
        Assert.Equal(3L, Assert.IsType<Post>(countries[1].GetRelation("post")).GetKey());
        Assert.Equal("Default", Assert.IsType<Post>(countries[2].GetRelation("post"))["title"]);
    }

    [Fact]
    public void ThroughScopeStillAppliesToGroupedOrPredicates()
    {
        using var db = OpenDatabase();
        var country = Model.Find<Country>(db, 1)!;
        var relation = country.HasManyThrough<Post, User>(db);
        relation.QueryBuilder.Where(query => query.Where("posts.id", 1).OrWhere("posts.id", 4));
        Assert.Equal(1L, Assert.Single(relation.Get()).GetKey());
        relation.WithTrashedParents();
        Assert.Equal(2, relation.Get().Count);
    }

    [Fact]
    public void SupportsPaginationAndCallerOwnedTransactions()
    {
        using var db = OpenDatabase();
        var country = Model.Find<Country>(db, 1)!;
        var page = country.HasManyThrough<Post, User>(db).OrderBy("posts.id").Paginate(1, 2);
        Assert.Equal(2, page.Total);
        Assert.Equal(2L, Assert.Single(page.Items).GetKey());
        using (var transaction = db.BeginTransaction())
        {
            Model.Find<User>(db, 1, transaction)!.Delete(db, transaction);
            Assert.Empty(country.HasManyThrough<Post, User>(db, transaction: transaction).Get());
            var eager = Model.Query<Country>(db, transaction).WithHasManyThrough<Post, User>("posts").Find(1)!;
            Assert.Empty(Assert.IsType<Post[]>(eager.GetRelation("posts")));
            transaction.Rollback();
        }
        Assert.Equal(2, country.HasManyThrough<Post, User>(db).Count());
    }

    [Fact]
    public void AvoidsRelatedQueriesForMissingParentKeys()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        Assert.Empty(Model.Query<Country>(db).Where("id", 99).WithHasManyThrough<Post, User>("posts").Get());
        Assert.Equal(1, db.ReaderCount);
        using var closed = new SqliteConnection("Data Source=:memory:");
        Assert.Null(new Country().HasOneThrough<Post, User>(closed).GetResults());
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE countries (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE users (id INTEGER PRIMARY KEY, country_id INTEGER, country_code TEXT, code TEXT, deleted_at TEXT); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, author_code TEXT, title TEXT, deleted_at TEXT); " +
            "INSERT INTO countries VALUES (1,'us'),(2,'ca'),(3,'empty'); " +
            "INSERT INTO users VALUES (1,1,'us','u1',NULL),(2,2,'ca','u2',NULL),(3,1,'us','u3','2026-01-01'); " +
            "INSERT INTO posts VALUES (1,1,'u1','A title',NULL),(2,1,'u1','Another title',NULL),(3,2,'u2','Canadian',NULL)," +
            "(4,3,'u3','Deleted intermediary',NULL),(5,1,'u1','Deleted post','2026-01-01')";
        command.ExecuteNonQuery();
        return db;
    }
}
