using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// BelongsToMany::addEagerConstraints, initRelation, match/buildDictionary, and
// Integration/Database/EloquentBelongsToManyTest::testBasicCreateAndRetrieve's loaded pivot contract.
public sealed class ManyToManyEagerLoadingTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed class Role : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }

    [Fact]
    public void LoadsAllParentsInOneRelatedQueryWithIndependentPivotValues()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var users = Model.Query<User>(db).OrderBy("id").WithBelongsToMany<Role>("roles",
            configure: relation => relation.WithPivot("flag").OrderByPivot("rank")).Get();
        Assert.Equal(2, db.ReaderCount);
        Assert.Equal(3, users.Count);
        Assert.All(users, user => Assert.True(user.RelationLoaded("roles")));
        var first = Assert.IsType<Role[]>(users[0].GetRelation("roles"));
        var second = Assert.IsType<Role[]>(users[1].GetRelation("roles"));
        Assert.Equal(new object?[] { 2L, 1L }, first.Select(role => role.GetKey()));
        var shared = Assert.Single(second);
        Assert.Equal(1L, shared.GetKey());
        Assert.NotSame(first[1], shared);
        var firstPivot = Assert.IsType<Pivot>(first[1].GetRelation("pivot"));
        var secondPivot = Assert.IsType<Pivot>(shared.GetRelation("pivot"));
        Assert.NotSame(firstPivot, secondPivot);
        Assert.Equal(1L, firstPivot["user_id"]);
        Assert.Equal(2L, secondPivot["user_id"]);
        Assert.Equal("selected", firstPivot["flag"]);
        Assert.Equal("other", secondPivot["flag"]);
        Assert.Empty(Assert.IsType<Role[]>(users[2].GetRelation("roles")));
        Assert.Contains("\"roles\":[]", users[2].ToJson());
    }

    [Fact]
    public void MatchesCustomStringKeysAndRenamedPivotAccessors()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).OrderBy("id")
            .WithBelongsToMany<Role>("permissions", "memberships", "member_code", "role_code", "code", "code",
                configure: relation => relation.As("membership").WithPivot("flag")).Get();
        var first = Assert.Single(Assert.IsType<Role[]>(users[0].GetRelation("permissions")));
        Assert.Equal(1L, first.GetKey());
        var pivot = Assert.IsType<Pivot>(first.GetRelation("membership"));
        Assert.Equal("u1", pivot["member_code"]);
        Assert.Equal("r1", pivot["role_code"]);
        Assert.Equal("custom", pivot["flag"]);
        Assert.False(first.RelationLoaded("pivot"));
        Assert.Equal(2L, Assert.Single(Assert.IsType<Role[]>(users[1].GetRelation("permissions"))).GetKey());
        Assert.Empty(Assert.IsType<Role[]>(users[2].GetRelation("permissions")));
    }

    [Fact]
    public void AppliesPivotConstraintsAndRelatedSoftDeleteScopes()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).OrderBy("id")
            .WithBelongsToMany<Role>("roles", configure: relation => relation.WherePivot("flag", "selected")).Get();
        Assert.Equal(1L, Assert.Single(Assert.IsType<Role[]>(users[0].GetRelation("roles"))).GetKey());
        Assert.Empty(Assert.IsType<Role[]>(users[1].GetRelation("roles")));
        var withDeleted = Model.Query<User>(db).WithBelongsToMany<Role>("roles", configure: relation =>
        {
            relation.WherePivot("flag", "selected");
            relation.WithTrashed().OrderBy("roles.id");
        }).Find(1)!;
        Assert.Equal(new object?[] { 1L, 3L }, Assert.IsType<Role[]>(withDeleted.GetRelation("roles")).Select(role => role.GetKey()));
    }

    [Fact]
    public void EagerLoadsOnlyTheRequestedPage()
    {
        using var db = OpenDatabase();
        var page = Model.Query<User>(db).OrderBy("id").WithBelongsToMany<Role>("roles").Paginate(1, 2);
        Assert.Equal(3, page.Total);
        var user = Assert.Single(page.Items);
        Assert.Equal(2L, user.GetKey());
        var role = Assert.Single(Assert.IsType<Role[]>(user.GetRelation("roles")));
        Assert.Equal(2L, Assert.IsType<Pivot>(role.GetRelation("pivot"))["user_id"]);
    }

    [Fact]
    public void SkipsRelatedQueriesForEmptyParentsOrMissingParentKeys()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        Assert.Empty(Model.Query<User>(db).Where("id", 99).WithBelongsToMany<Role>("roles").Get());
        Assert.Equal(1, db.ReaderCount);
        var user = Model.Query<User>(db).Where("id", 3)
            .WithBelongsToMany<Role>("roles", "memberships", "member_code", "role_code", "code", "code").First()!;
        Assert.Equal(2, db.ReaderCount);
        Assert.Empty(Assert.IsType<Role[]>(user.GetRelation("roles")));
    }

    [Fact]
    public void UsesTheCallerOwnedTransactionForEagerQueries()
    {
        using var db = OpenDatabase();
        using (var transaction = db.BeginTransaction())
        {
            Model.Find<User>(db, 3, transaction)!.BelongsToMany<Role>(db, transaction: transaction).Attach(2);
            var user = Model.Query<User>(db, transaction).WithBelongsToMany<Role>("roles").Find(3)!;
            Assert.Equal(2L, Assert.Single(Assert.IsType<Role[]>(user.GetRelation("roles"))).GetKey());
            transaction.Rollback();
        }
        var reloaded = Model.Query<User>(db).WithBelongsToMany<Role>("roles").Find(3)!;
        Assert.Empty(Assert.IsType<Role[]>(reloaded.GetRelation("roles")));
    }

    [Fact]
    public void SupportsSelfReferentialRelationshipsWithExplicitKeys()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).OrderBy("id")
            .WithBelongsToMany<User>("friends", "friendships", "user_id", "friend_id").Get();
        Assert.Equal(2L, Assert.Single(Assert.IsType<User[]>(users[0].GetRelation("friends"))).GetKey());
        Assert.Equal(1L, Assert.Single(Assert.IsType<User[]>(users[1].GetRelation("friends"))).GetKey());
        Assert.Empty(Assert.IsType<User[]>(users[2].GetRelation("friends")));
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE roles (id INTEGER PRIMARY KEY, code TEXT, deleted_at TEXT); " +
            "CREATE TABLE role_user (user_id INTEGER, role_id INTEGER, flag TEXT, rank INTEGER, deleted_at TEXT); " +
            "CREATE TABLE memberships (member_code TEXT, role_code TEXT, flag TEXT); " +
            "CREATE TABLE friendships (user_id INTEGER, friend_id INTEGER); " +
            "INSERT INTO users VALUES (1,'u1'),(2,'u2'),(3,NULL); " +
            "INSERT INTO roles VALUES (1,'r1',NULL),(2,'r2',NULL),(3,'r3','2026-01-01'); " +
            "INSERT INTO role_user VALUES (1,1,'selected',2,NULL),(1,2,'other',1,NULL),(2,1,'other',3,NULL),(1,3,'selected',4,NULL); " +
            "INSERT INTO memberships VALUES ('u1','r1','custom'),('u2','r2','custom'); " +
            "INSERT INTO friendships VALUES (1,2),(2,1)";
        command.ExecuteNonQuery();
        return db;
    }
}
