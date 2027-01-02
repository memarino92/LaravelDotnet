using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Pagination;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class ModelUnionQueryTests
{
    private class Post : Model { public override string Table => "test_posts"; public override bool UsesSoftDeletes => true; public override bool Timestamps => false; }
    private class User : Model { public override string Table => "test_users"; public override bool UsesSoftDeletes => true; public override bool Timestamps => false; }
    private sealed class LimitedUser : User { public static void Boot() => AddGlobalScope<LimitedUser>("limit", query => query.Limit(1)); }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "model-union-queries.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table test_posts (id integer primary key, title text, user_id integer, deleted_at text); create table test_users (id integer primary key, name text, deleted_at text); insert into test_posts values (1,'A',2,null),(2,'B',1,null),(3,'bravo',3,'2000-01-01 00:00:00'),(4,'charlie',4,null); insert into test_users values (1,'A',null),(2,'C','2000-01-01 00:00:00'),(3,'alpha',null),(4,'bravo',null)";
        command.ExecuteNonQuery(); return db;
    }
    private static ModelQuery<Post> Build(CountingDbConnection db, JsonElement row)
    {
        var posts = Model.Query<Post>(db); posts.QueryBuilder.Select("id", "title as label", "user_id as rank");
        ModelQuery<User> users = Model.Query<User>(db); users.QueryBuilder.Select("id", "name as label", "id as rank");
        var all = row.GetProperty("all").GetBoolean();
        switch (row.GetProperty("shape").GetString())
        {
            case "all": users.WithTrashed(); posts.Union(users, all); break;
            case "deleted": users.OnlyTrashed(); posts.Union(users, all); break;
            case "limited":
                var limited = Model.Query<LimitedUser>(db); limited.QueryBuilder.Select("id", "name as label", "id as rank"); posts.Union(limited, all); break;
            case "same":
                posts.Where("id", "<=", 2); var arm = Model.Query<Post>(db).Where("id", ">=", 2); arm.QueryBuilder.Select("id", "title as label", "user_id as rank"); posts.Union(arm, all); break;
            default: if (all) Assert.Same(posts, posts.UnionAll(users)); else posts.Union(users); break;
        }
        var direction = row.GetProperty("direction").GetString()!;
        return posts.OrderBy("label", direction).OrderBy("rank", direction).OrderBy("id", direction);
    }
    [Theory, MemberData(nameof(Cases))]
    public void ScopedModelUnionsAndCursorPagesMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var inner = Database(); using var db = new CountingDbConnection(inner);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), JsonSerializer.SerializeToNode(Build(db, row).Get().Select(model => model.ToDictionary()))));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("baseItems").GetRawText()), JsonSerializer.SerializeToNode(Build(db, row).ToBase().Get(db))));
        Assert.Equal(row.GetProperty("count").GetInt64(), Build(db, row).Count());
        foreach (var frame in row.GetProperty("frames").EnumerateArray())
        {
            var incoming = frame.GetProperty("cursor");
            var cursor = incoming.ValueKind == JsonValueKind.Null ? null : new Cursor(incoming.EnumerateObject().Where(pair => pair.Name != "_pointsToNextItems")
                .ToDictionary(pair => pair.Name, pair => pair.Value.ValueKind == JsonValueKind.String ? (object?)pair.Value.GetString() : pair.Value.GetInt64()), incoming.GetProperty("_pointsToNextItems").GetBoolean());
            var reads = db.ReaderCount; var scalars = db.ScalarCount;
            var page = Build(db, row).CursorPaginate(row.GetProperty("perPage").GetInt32(), cursor, "after");
            Assert.All(page, model => Assert.IsType<Post>(model));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("array").GetRawText()), JsonNode.Parse(page.ToJson())), "Expected: " + frame.GetProperty("array") + " Actual: " + page.ToJson());
            Assert.Equal(frame.GetProperty("queries").GetInt32(), db.ReaderCount - reads); Assert.Equal(scalars, db.ScalarCount);
        }
    }
    [Fact]
    public void ToBaseSnapshotsScopesWithoutExecutingOrMutatingSourceQueries()
    {
        using var inner = Database(); using var db = new CountingDbConnection(inner); var clones = 0;
        var source = Model.Query<User>(db).Where("id", ">", 1).OnClone(_ => clones++);
        var snapshot = source.ToBase(); Assert.Equal(0, clones); Assert.Equal(0, db.ReaderCount); Assert.Equal(0, db.ScalarCount);
        source.WithTrashed().Where("id", "<", 4);
        Assert.Equal(new object?[] { 3L, 4L }, snapshot.OrderBy("id").Get(db).Select(row => row["id"]));
        snapshot.Where("id", ">", 3);
        Assert.Equal(new object?[] { 2L, 3L }, source.OrderBy("id").Get().Select(model => model["id"]));
    }
    [Fact]
    public void RawUnionArmsUseRootTransactionAndHydrateTheRootModel()
    {
        using var db = Database(); using var transaction = db.BeginTransaction(); using var insert = db.CreateCommand(); insert.Transaction = transaction;
        insert.CommandText = "insert into test_users values (5,'transaction',null)"; insert.ExecuteNonQuery();
        var root = Model.Query<Post>(db, transaction).Where("id", ">", 10); root.QueryBuilder.Select("id");
        var arm = Model.Query<User>(db, transaction).Where("id", 5); arm.QueryBuilder.Select("id");
        Assert.Same(root, root.UnionAll(arm.ToBase()));
        var model = Assert.Single(root.Get()); Assert.IsType<Post>(model); Assert.Equal(5L, model["id"]); Assert.True(model.Exists);
        transaction.Rollback(); Assert.Null(Model.Query<User>(db).Find(5));
    }
}
