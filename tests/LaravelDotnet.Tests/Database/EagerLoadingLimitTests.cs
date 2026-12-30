using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// Integration/Database/EloquentEagerLoadingLimitTest::testHasMany, testHasManyWithOffset,
// testBelongsToMany and testBelongsToManyWithOffset.
public sealed class EagerLoadingLimitTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed class Post : Model { public override bool Timestamps => false; }
    private sealed class Role : Model { public override bool Timestamps => false; }

    [Theory]
    [InlineData(0, 3, 2, 6, 5)]
    [InlineData(1, 2, 1, 5, 4)]
    public void LimitsHasManyPerParentWithOptionalOffset(int offset, long first, long second, long third, long fourth)
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var users = Model.Query<User>(db).OrderBy("id").WithHasMany<Post>("posts",
            configure: query => query.OrderBy("id", "desc").Limit(2).Offset(offset)).Get();
        Assert.Equal(2, db.ReaderCount);
        var posts1 = Assert.IsType<Post[]>(users[0].GetRelation("posts"));
        var posts2 = Assert.IsType<Post[]>(users[1].GetRelation("posts"));
        Assert.Equal(new object?[] { first, second }, posts1.Select(post => post.GetKey()));
        Assert.Equal(new object?[] { third, fourth }, posts2.Select(post => post.GetKey()));
        Assert.All(posts1.Concat(posts2), post => Assert.DoesNotContain("laravel_row", post.GetAttributes().Keys));
        Assert.Empty(Assert.IsType<Post[]>(users[2].GetRelation("posts")));
    }

    [Theory]
    [InlineData(0, 3, 2, 6, 5)]
    [InlineData(1, 2, 1, 5, 4)]
    public void LimitsManyToManyPerPivotParentWithOptionalOffset(int offset, long first, long second, long third, long fourth)
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var users = Model.Query<User>(db).OrderBy("id").WithBelongsToMany<Role>("roles",
            configure: query => query.OrderBy("roles.id", "desc").Limit(2).Offset(offset)).Get();
        Assert.Equal(2, db.ReaderCount);
        var roles1 = Assert.IsType<Role[]>(users[0].GetRelation("roles"));
        var roles2 = Assert.IsType<Role[]>(users[1].GetRelation("roles"));
        Assert.Equal(new object?[] { first, second }, roles1.Select(role => role.GetKey()));
        Assert.Equal(new object?[] { third, fourth }, roles2.Select(role => role.GetKey()));
        Assert.All(roles1.Concat(roles2), role => Assert.DoesNotContain("laravel_row", role.GetAttributes().Keys));
        Assert.Equal(2L, Assert.IsType<Pivot>(roles2[0].GetRelation("pivot"))["user_id"]);
    }

    [Fact]
    public void AppliesHasOneOffsetsWithinEachParentGroup()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).OrderBy("id").WithHasOne<Post>("post",
            configure: query => query.OrderBy("id", "desc").Offset(1)).Get();
        Assert.Equal(2L, Assert.IsType<Post>(users[0].GetRelation("post")).GetKey());
        Assert.Equal(5L, Assert.IsType<Post>(users[1].GetRelation("post")).GetKey());
        Assert.Null(users[2].GetRelation("post"));
    }

    [Fact]
    public void ZeroLimitsReturnEmptyRelationsAndDirectLimitsRemainGlobal()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WithHasMany<Post>("posts", configure: query => query.Limit(0))
            .WithBelongsToMany<Role>("roles", configure: query => query.Limit(0)).Get();
        Assert.All(users, user =>
        {
            Assert.Empty(Assert.IsType<Post[]>(user.GetRelation("posts")));
            Assert.Empty(Assert.IsType<Role[]>(user.GetRelation("roles")));
        });
        Assert.Single(Model.Query<Post>(db).OrderBy("id").Limit(1).Get());
        Assert.Single(users[0].HasMany<Post>(db).Limit(1).Get());
    }

    [Fact]
    public void GroupLimitPreservesBoundSelectFilterAndOrderExpressions()
    {
        using var db = OpenDatabase();
        var query = new SqliteQueryBuilder("posts").Select("id", "user_id").SelectRaw("? as marker", "bound")
            .Where("id", ">", 0).OrderByRaw("case when id = ? then 0 else 1 end", 2).OrderBy("id")
            .GroupLimit(1, "user_id");
        Assert.Contains("row_number() over (partition by \"user_id\"", query.ToSql());
        var rows = query.Get(db);
        Assert.Equal(new object?[] { 2L, 4L }, rows.Select(row => row["id"]));
        Assert.All(rows, row =>
        {
            Assert.Equal("bound", row["marker"]);
            Assert.DoesNotContain("laravel_row", row.Keys);
        });
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER); " +
            "CREATE TABLE roles (id INTEGER PRIMARY KEY); " +
            "CREATE TABLE role_user (user_id INTEGER, role_id INTEGER); " +
            "INSERT INTO users VALUES (1),(2),(3); " +
            "INSERT INTO posts VALUES (1,1),(2,1),(3,1),(4,2),(5,2),(6,2); " +
            "INSERT INTO roles VALUES (1),(2),(3),(4),(5),(6); " +
            "INSERT INTO role_user VALUES (1,1),(1,2),(1,3),(2,4),(2,5),(2,6)";
        command.ExecuteNonQuery();
        return db;
    }
}
