using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Pagination;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class ModelCursorPaginationTests
{
    private class User : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class SmallUser : User { public override int PerPage => 1; }
    private sealed class LimitedUser : User { public static void Boot() => AddGlobalScope<LimitedUser>("limit", query => query.Limit(1)); }
    private sealed class DateUser : User { protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string> { ["created_at"] = "datetime" }; }
    private sealed class Post : Model { public override string Table => "posts"; public override bool Timestamps => false; public override bool UsesSoftDeletes => true; }
    private static SqliteConnection Database()
    {
        var db = SimplePaginationTests.Database(); using var setup = db.CreateCommand();
        setup.CommandText = "alter table users add column priority integer default 0; alter table users add column created_at text default '2000-01-01 00:00:00'; update users set priority = (id - 1) / 2; create table posts (id integer primary key, user_id integer, title text, deleted_at text); insert into posts select id, id, 'post' || id, null from users";
        setup.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "model-cursor-pagination.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static Cursor? ReadCursor(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        var parameters = value.EnumerateObject().Where(pair => pair.Name != "_pointsToNextItems").ToDictionary(pair => pair.Name, pair => pair.Value.ValueKind == JsonValueKind.String ? (object?)pair.Value.GetString() : pair.Value.GetInt64());
        return new(parameters, value.GetProperty("_pointsToNextItems").GetBoolean());
    }
    private static void Configure(SqliteQueryBuilder query, JsonElement row, bool raw)
    {
        query.Where("id", "<=", row.GetProperty("maximum").GetInt32()).Select("id", "email", "priority");
        switch (row.GetProperty("order").GetString())
        {
            case "default" when raw: query.OrderBy("id"); break;
            case "qualified": query.OrderBy("users.id"); break;
            case "mixed": query.OrderBy("priority").OrderByDesc("id"); break;
            case "alias": query.SelectRaw("(id + 10) as rank").OrderBy("rank"); break;
            case "date": query.AddSelect("created_at").OrderBy("created_at").OrderBy("id"); break;
        }
        if (row.GetProperty("offset").ValueKind != JsonValueKind.Null) query.Offset(row.GetProperty("offset").GetInt64());
    }
    private static (string Json, IReadOnlyDictionary<string, object?> Options) Models<T>(JsonElement row, CountingDbConnection db, Cursor? cursor) where T : Model, new()
    {
        var query = Model.Query<T>(db); var kind = row.GetProperty("kind").GetString();
        if (kind == "all") query.WithTrashed(); if (kind == "deleted") query.OnlyTrashed();
        if (kind == "eager") query.WithHasMany<Post>("posts", configure: posts => posts.QueryBuilder.Select("id", "user_id", "title"));
        Configure(query.QueryBuilder, row, raw: false); var result = query.CursorPaginate(row.GetProperty("perPage").GetInt32(), cursor, "after");
        return (result.ToJson(), result.Options);
    }
    [Theory, MemberData(nameof(Cases))]
    public void ModelAndRawCursorPagesMatchPinnedLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var inner = Database(); using var db = new CountingDbConnection(inner);
        foreach (var frame in row.GetProperty("frames").EnumerateArray())
        {
            var readers = db.ReaderCount; var scalars = db.ScalarCount; var cursor = ReadCursor(frame.GetProperty("cursor")); string json; IReadOnlyDictionary<string, object?> options;
            switch (row.GetProperty("kind").GetString())
            {
                case "raw":
                    var query = new SqliteQueryBuilder("users"); Configure(query, row, raw: true);
                    var result = query.CursorPaginate(db, row.GetProperty("perPage").GetInt32(), cursor, "after", transaction: null); json = result.ToJson(); options = result.Options; break;
                case "small": (json, options) = Models<SmallUser>(row, db, cursor); break;
                case "limited": (json, options) = Models<LimitedUser>(row, db, cursor); break;
                case "date": (json, options) = Models<DateUser>(row, db, cursor); break;
                default: (json, options) = Models<User>(row, db, cursor); break;
            }
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("array").GetRawText()), JsonNode.Parse(json)), "Expected: " + frame.GetProperty("array").GetRawText() + " Actual: " + json);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("options").GetRawText()), JsonSerializer.SerializeToNode(options)));
            Assert.Equal(frame.GetProperty("queries").GetInt32(), db.ReaderCount - readers); Assert.Equal(0, db.ScalarCount - scalars);
        }
    }
    [Fact]
    public void QualifiedQueriesStillAcceptLegacySuffixCursorParameters()
    {
        using var db = Database(); var legacy = new Cursor(new Dictionary<string, object?> { ["id"] = 2 });
        var page = new SqliteQueryBuilder("users").OrderBy("users.id").CursorPaginate(db, 2, legacy);
        Assert.Equal(new object?[] { 3L, 4L }, page.Items.Select(item => item["id"])); Assert.Equal(4L, page.NextCursor!.Parameter("users.id"));
    }
    [Fact]
    public void ModelCursorReadsUseCallerTransactionsAndHydrateModels()
    {
        using var db = Database(); using var transaction = db.BeginTransaction(); using var insert = db.CreateCommand(); insert.Transaction = transaction;
        insert.CommandText = "insert into users (id,email,deleted_at,priority) values (7, 'transaction@example.com', null, 3)"; insert.ExecuteNonQuery();
        var page = Model.Query<User>(db, transaction).Where("id", ">", 6).CursorPaginate(2); Assert.Equal(7L, Assert.Single(page)["id"]); transaction.Rollback();
        Assert.Empty(Model.Query<User>(db).Where("id", ">", 6).CursorPaginate(2));
    }
}
