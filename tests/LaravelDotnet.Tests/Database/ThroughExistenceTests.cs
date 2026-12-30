using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// Through integration suites::testWhereHasOnARelationWithCustomIntermediateAndLocalKey,
// and QueriesRelationships count/absence contracts with intermediate soft-delete scopes.
public sealed class ThroughExistenceTests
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
    public void FiltersThroughExistenceAbsenceAndCountsInOneQuery()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var countries = Model.Query<Country>(db).WhereHasManyThrough<Post, User>().OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, countries.Select(country => country.GetKey()));
        Assert.Equal(1, db.ReaderCount);
        Assert.Equal(new object?[] { 3L, 4L }, Model.Query<Country>(db).WhereDoesntHaveManyThrough<Post, User>()
            .OrderBy("id").Get().Select(country => country.GetKey()));
        Assert.Equal(1L, Assert.Single(Model.Query<Country>(db).WhereHasManyThrough<Post, User>(count: 2).Get()).GetKey());
        Assert.Equal(new object?[] { 1L, 2L }, Model.Query<Country>(db).WhereHasOneThrough<Post, User>().OrderBy("id").Get().Select(country => country.GetKey()));
        Assert.Equal(new object?[] { 3L, 4L }, Model.Query<Country>(db).WhereDoesntHaveOneThrough<Post, User>()
            .OrderBy("id").Get().Select(country => country.GetKey()));
    }

    [Fact]
    public void AppliesCustomIntermediateAndLocalKeys()
    {
        using var db = OpenDatabase();
        var countries = Model.Query<Country>(db).WhereHasManyThrough<Post, User>(
            query => query.Where("posts.title", "By Bob"), "country_code", "author_code", "code", "code").Get();
        Assert.Equal(2L, Assert.Single(countries).GetKey());
        var one = Model.Query<Country>(db).WhereHasOneThrough<Post, User>(
            query => query.Where("posts.title", "By Bob"), "country_code", "author_code", "code", "code").Get();
        Assert.Equal(2L, Assert.Single(one).GetKey());
    }

    [Fact]
    public void PreservesIntermediateAndRelatedSoftDeleteControls()
    {
        using var db = OpenDatabase();
        var included = Model.Query<Country>(db).WhereHasManyThrough<Post, User>(query => query.WithTrashedParents())
            .OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L, 3L }, included.Select(country => country.GetKey()));
        var deleted = Model.Query<Country>(db).WhereHasManyThrough<Post, User>(query => query.OnlyTrashed()).Get();
        Assert.Equal(1L, Assert.Single(deleted).GetKey());
        var onlyIntermediate = Model.Query<Country>(db).WhereHasManyThrough<Post, User>(query =>
        {
            query.WithTrashed();
            query.Where("posts.title", "Intermediate deleted");
        }).Get();
        Assert.Empty(onlyIntermediate);
    }

    [Fact]
    public void GroupsOrCallbacksAndComposesNestedRelationshipFilters()
    {
        using var db = OpenDatabase();
        var countries = Model.Query<Country>(db).WhereHasManyThrough<Post, User>(query =>
            query.QueryBuilder.Where("posts.title", "missing").OrWhere("posts.title", "By Bob")).Get();
        Assert.Equal(2L, Assert.Single(countries).GetKey());
        var nested = Model.Query<Country>(db).WhereHasManyThrough<Post, User>(post =>
            post.WhereHasMany<Comment>(comment => comment.Where("body", "match"))).Get();
        Assert.Equal(2L, Assert.Single(nested).GetKey());
    }

    [Fact]
    public void AliasesTheIntermediateWhenItMatchesTheOuterModelTable()
    {
        using var db = OpenDatabase();
        var managers = Model.Query<User>(db).WhereHasManyThrough<Post, User>(
            query => query.Where("posts.title", "By Bob"), firstKey: "manager_id").Get();
        Assert.Equal(1L, Assert.Single(managers).GetKey());
        var all = Model.Query<User>(db).WhereHasManyThrough<Post, User>(firstKey: "manager_id").OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, all.Select(user => user.GetKey()));
    }

    [Fact]
    public void AliasesBothSelfThroughTablesAndKeepsTheirScopesSeparate()
    {
        using var db = OpenDatabase();
        var nodes = Model.Query<Node>(db).WhereHasManyThrough<Node, Node>(firstKey: "parent_id", secondKey: "parent_id")
            .OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 2L }, nodes.Select(node => node.GetKey()));
        var match = Model.Query<Node>(db).WhereHasManyThrough<Node, Node>(
            query => query.Where(query.Qualify("id"), 5), firstKey: "parent_id", secondKey: "parent_id").Get();
        Assert.Equal(2L, Assert.Single(match).GetKey());
        var two = Model.Query<Node>(db).WhereHasManyThrough<Node, Node>(query => query.WithTrashed(),
            firstKey: "parent_id", secondKey: "parent_id", count: 2).Get();
        Assert.Equal(2L, Assert.Single(two).GetKey());
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE countries (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE users (id INTEGER PRIMARY KEY, country_id INTEGER, country_code TEXT, code TEXT, manager_id INTEGER, deleted_at TEXT); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, author_code TEXT, title TEXT, deleted_at TEXT); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, post_id INTEGER, body TEXT); " +
            "CREATE TABLE nodes (id INTEGER PRIMARY KEY, parent_id INTEGER, deleted_at TEXT); " +
            "INSERT INTO countries VALUES (1,'us'),(2,'ca'),(3,'mx'),(4,'empty'); " +
            "INSERT INTO users VALUES (1,1,'us','u1',NULL,NULL),(2,2,'ca','u2',1,NULL),(3,3,'mx','u3',1,'2026-01-01'),(4,1,'us','u4',2,NULL); " +
            "INSERT INTO posts VALUES (1,1,'u1','A',NULL),(2,1,'u1','B',NULL),(3,2,'u2','By Bob',NULL)," +
            "(4,3,'u3','Intermediate deleted',NULL),(5,1,'u1','Related deleted','2026-01-01'),(6,4,'u4','By Dan',NULL); " +
            "INSERT INTO comments VALUES (1,3,'match'),(2,1,'other'); " +
            "INSERT INTO nodes VALUES (1,NULL,NULL),(2,1,NULL),(3,2,NULL),(4,3,'2026-01-01'),(5,3,NULL)";
        command.ExecuteNonQuery();
        return db;
    }
}
