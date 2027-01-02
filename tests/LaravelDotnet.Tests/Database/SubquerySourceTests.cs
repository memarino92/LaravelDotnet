using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Pagination;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class SubquerySourceTests
{
    private class Post : Model
    {
        public override string Table => "test_posts";
        public override bool Timestamps => false;
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string> { ["created_at"] = "datetime" };
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "subquery-sources.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table test_posts (id integer primary key, user_id integer, title text, created_at text); create table test_users (id integer primary key, name text, created_at text); insert into test_users values (1,'User 1','2000-01-01 00:00:00'),(2,'User 2','2000-01-01 00:00:00')";
        command.ExecuteNonQuery();
        for (var id = 1; id <= 6; id++)
        {
            command.CommandText = $"insert into test_posts values ({id},{id%2+1},'Title {id}','2000-01-01 00:{id:00}:00')"; command.ExecuteNonQuery();
        }
        return db;
    }
    private static SqliteQueryBuilder Source(JsonElement row)
    {
        var source = new SqliteQueryBuilder("test_posts");
        return row.GetProperty("shape").GetString() switch
        {
            "bound" => source.Where("id", ">", 1).OrderByDesc("id").Limit(3),
            "union" => source.Where("id", "<=", 2).UnionAll(new SqliteQueryBuilder("test_posts").Where("id", ">", 2)),
            "nested" => new SqliteQueryBuilder("test_posts").FromSub(source.Where("id", ">", 1), "nested").Select("nested.*"),
            _ => source
        };
    }
    private static void Configure(SqliteQueryBuilder query, JsonElement row)
    {
        query.Select("posts.*").Where("posts.id", "<=", 5);
        if (row.GetProperty("joined").GetBoolean()) query.JoinSub(new SqliteQueryBuilder("test_users").Select("id", "name").Where("id", ">", 0), "users", "users.id", "=", "posts.user_id");
    }
    private static SqliteQueryBuilder Raw(JsonElement row)
    {
        var query = new SqliteQueryBuilder("test_posts").FromSub(Source(row), "posts"); Configure(query, row);
        if (row.GetProperty("direction").GetString() == "latest") query.Latest(); else query.Oldest();
        return query.OrderBy("posts.id");
    }
    private static ModelQuery<Post> Models(CountingDbConnection db, JsonElement row)
    {
        var query = Model.Query<Post>(db).FromSub(Source(row), "posts"); Configure(query.QueryBuilder, row);
        if (row.GetProperty("direction").GetString() == "latest") query.Latest(); else query.Oldest();
        return query.OrderBy("posts.id");
    }
    [Theory, MemberData(nameof(Cases))]
    public void SubquerySourcesAndJoinedCursorOrderingMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var inner = Database(); using var db = new CountingDbConnection(inner);
        var model = row.GetProperty("kind").GetString() == "model";
        var items = model ? JsonSerializer.SerializeToNode(Models(db, row).Get().Select(item => item.ToDictionary())) : JsonSerializer.SerializeToNode(Raw(row).Get(db));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), items));
        Assert.Equal(row.GetProperty("count").GetInt64(), model ? Models(db, row).Count() : Raw(row).Count(db));
        foreach (var frame in row.GetProperty("frames").EnumerateArray())
        {
            var incoming = frame.GetProperty("cursor");
            var cursor = incoming.ValueKind == JsonValueKind.Null ? null : new Cursor(incoming.EnumerateObject().Where(pair => pair.Name != "_pointsToNextItems")
                .ToDictionary(pair => pair.Name, pair => pair.Value.ValueKind == JsonValueKind.String ? (object?)pair.Value.GetString() : pair.Value.GetInt64()), incoming.GetProperty("_pointsToNextItems").GetBoolean());
            var reads = db.ReaderCount; var scalars = db.ScalarCount;
            var json = model ? Models(db, row).CursorPaginate(row.GetProperty("perPage").GetInt32(), cursor, "after").ToJson()
                : Raw(row).CursorPaginate(db, row.GetProperty("perPage").GetInt32(), cursor, "after", transaction: null).ToJson();
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("array").GetRawText()), JsonNode.Parse(json)), "Expected: " + frame.GetProperty("array") + " Actual: " + json);
            Assert.Equal(frame.GetProperty("queries").GetInt32(), db.ReaderCount - reads); Assert.Equal(scalars, db.ScalarCount);
        }
    }
    [Fact]
    public void SourceSnapshotsReplaceBindingsAndCloneIndependently()
    {
        using var db = Database();
        var source = new SqliteQueryBuilder("test_posts").Where("id", ">", 2);
        var query = new SqliteQueryBuilder("test_posts").FromSub(source, "posts").OrderBy("id");
        var clone = query.Clone(); source.Where("id", ">", 5);
        Assert.Equal(new object?[] { 3L, 4L, 5L, 6L }, query.Get(db).Select(row => row["id"]));
        query.FromSub(new SqliteQueryBuilder("test_posts").Where("id", "<", 2), "posts");
        using var command = query.CreateCommand(db); Assert.Single(command.Parameters.Cast<System.Data.Common.DbParameter>());
        Assert.Equal(1L, Assert.Single(query.Get(db))["id"]);
        Assert.Equal(4, clone.Get(db).Count);
    }
    [Fact]
    public void TypedModelSourcesSnapshotPreparationAndUseTheOuterTransaction()
    {
        using var db = Database(); using var transaction = db.BeginTransaction(); using var insert = db.CreateCommand(); insert.Transaction = transaction;
        insert.CommandText = "insert into test_posts values (7,1,'transaction','2000-01-01 00:07:00')"; insert.ExecuteNonQuery();
        var source = Model.Query<Post>(db, transaction).Where("id", 7);
        var query = Model.Query<Post>(db, transaction); Assert.Same(query, query.FromSub(source, "test_posts"));
        source.Where("id", ">", 7);
        Assert.Equal(7L, Assert.Single(query.Get())["id"]); transaction.Rollback();
        Assert.Empty(Model.Query<Post>(db).FromSub(new SqliteQueryBuilder("test_posts").Where("id", 7), "test_posts").Get());
    }
}
