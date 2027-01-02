using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Pagination;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class UnionCursorQueryTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "union-cursor-queries.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table test_posts (id integer primary key, title text, user_id integer); create table test_users (id integer primary key, name text); insert into test_posts values (1,'A',2),(2,'B',1),(3,'bravo',3),(4,'charlie',4); insert into test_users values (1,'A'),(2,'C'),(3,'alpha'),(4,'bravo')";
        command.ExecuteNonQuery(); return db;
    }
    private static SqliteQueryBuilder Build(JsonElement row)
    {
        var posts = new SqliteQueryBuilder("test_posts").Select("id", "title as label", "user_id as rank");
        var users = new SqliteQueryBuilder("test_users").Select("id", "name as label", "id as rank");
        switch (row.GetProperty("shape").GetString())
        {
            case "plain": posts.Where("user_id", "<=", 2); users = new SqliteQueryBuilder("test_posts").Select("id", "title as label", "user_id as rank").Where("user_id", ">=", 2); break;
            case "expression": posts.Select("id", "user_id as rank").SelectRaw("UPPER(title) as label"); users.Select("id", "id as rank").SelectRaw("UPPER(name) as label"); break;
            case "bounds": posts.OrderByDesc("id").Limit(2); users.Limit(2); break;
            case "nested": users.Where("id", "<=", 2).UnionAll(new SqliteQueryBuilder("test_users").Select("id", "name as label", "id as rank").Where("id", ">", 2)); break;
            case "binding": posts.SelectRaw("? as marker", "posts").Where("id", "<=", 3); users.SelectRaw("? as marker", "users").Where("id", ">=", 2); break;
        }
        posts.Union(users, row.GetProperty("all").GetBoolean());
        if (row.GetProperty("shape").GetString() == "bounds") posts.Limit(3).Offset(1);
        var direction = row.GetProperty("direction").GetString()!;
        return posts.OrderBy("label", direction).OrderBy("rank", direction).OrderBy("id", direction);
    }
    [Theory, MemberData(nameof(Cases))]
    public void CompoundQueriesAndCursorPagesMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var inner = Database(); using var db = new CountingDbConnection(inner);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), JsonSerializer.SerializeToNode(Build(row).Get(db))));
        Assert.Equal(row.GetProperty("count").GetInt64(), Build(row).Count(db));
        Assert.Equal(row.GetProperty("paginationCount").GetInt64(), Build(row).GetCountForPagination(db));
        if (row.GetProperty("shape").GetString() == "nested")
        {
            var traversed = new List<IReadOnlyDictionary<string, object?>>(); Cursor? next = null;
            for (var step = 0; step < 10; step++)
            {
                var page = Build(row).CursorPaginate(db, row.GetProperty("perPage").GetInt32(), next);
                traversed.AddRange(page.Items); next = page.NextCursor;
                if (next is null) break;
            }
            Assert.Null(next);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), JsonSerializer.SerializeToNode(traversed)));
        }
        foreach (var frame in row.GetProperty("frames").EnumerateArray())
        {
            var incoming = frame.GetProperty("cursor");
            var cursor = incoming.ValueKind == JsonValueKind.Null ? null : new Cursor(incoming.EnumerateObject().Where(pair => pair.Name != "_pointsToNextItems")
                .ToDictionary(pair => pair.Name, pair => pair.Value.ValueKind == JsonValueKind.String ? (object?)pair.Value.GetString() : pair.Value.GetInt64()), incoming.GetProperty("_pointsToNextItems").GetBoolean());
            var reads = db.ReaderCount; var scalars = db.ScalarCount;
            var page = Build(row).CursorPaginate(db, row.GetProperty("perPage").GetInt32(), cursor, "after", transaction: null);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("array").GetRawText()), JsonNode.Parse(page.ToJson())), "Expected: " + frame.GetProperty("array") + " Actual: " + page.ToJson());
            Assert.Equal(frame.GetProperty("queries").GetInt32(), db.ReaderCount - reads); Assert.Equal(scalars, db.ScalarCount);
        }
    }
    [Fact]
    public void UnionSnapshotsCloneAndSubqueryBindingsRemainIndependent()
    {
        using var db = Database();
        var arm = new SqliteQueryBuilder("test_users").Select("id").Where("id", ">=", 3);
        var query = new SqliteQueryBuilder("test_posts").Select("id").Where("id", "<=", 2).UnionAll(arm).OrderBy("id");
        var clone = query.Clone().Where("id", ">", 1);
        arm.Where("id", ">", 4);
        var sql = query.ToSql(); Assert.Equal(sql, query.ToSql());
        Assert.Equal(new object?[] { 1L, 2L, 3L, 4L }, query.Get(db).Select(row => row["id"]));
        Assert.Equal(new object?[] { 2L, 3L, 4L }, clone.Get(db).Select(row => row["id"]));
        var outer = new SqliteQueryBuilder("test_posts").Select("test_posts.id").JoinSub(query, "matched", "matched.id", "test_posts.id").OrderBy("test_posts.id");
        Assert.Equal(4, outer.Get(db).Count);
    }
    [Fact]
    public void UnionBindingsDoNotRewriteQuotedTokensAndReorderClearsBothOrders()
    {
        using var db = Database();
        var arm = new SqliteQueryBuilder("test_users").SelectRaw("id, '@p0' as label /* @p0 */").Where("id", ">", 2);
        var query = new SqliteQueryBuilder("test_posts").SelectRaw("id, '@p0' as label").Where("id", "<=", 2).OrderByRaw("case when id = ? then 0 else id end", 2).UnionAll(arm).OrderByRaw("id desc");
        Assert.Equal(new object?[] { 4L, 3L, 2L, 1L }, query.Get(db).Select(row => row["id"]));
        Assert.All(query.Get(db), row => Assert.Equal("@p0", row["label"]));
        query.Reorder("id"); Assert.Equal(new object?[] { 1L, 2L, 3L, 4L }, query.Get(db).Select(row => row["id"]));
    }
}
