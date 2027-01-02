using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Pagination;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class ModelTimestampOrderingTests
{
    private class Post : Model
    {
        public override string Table => "test_posts";
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string>
        { ["created_at"] = "datetime", ["published_at"] = "datetime" };
    }
    private sealed class CustomPost : Post { public override string? CreatedAtColumn => "published_at"; }
    private sealed class DisabledPost : Post { public override string? CreatedAtColumn => null; }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "model-timestamp-ordering.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void TimestampOrderingAndCursorPagesMatchLaravel(int index, string reference)
    {
        _ = index;
        using var document = JsonDocument.Parse(reference);
        var row = document.RootElement;
        using var inner = new SqliteConnection("Data Source=:memory:"); inner.Open();
        using var setup = inner.CreateCommand();
        setup.CommandText = "create table test_posts (id integer primary key, user_id integer, title text, created_at text, published_at text); create table test_users (id integer primary key, created_at text); insert into test_users values (1, '2000-01-01 00:00:00')";
        setup.ExecuteNonQuery();
        for (var id = 1; id <= 6; id++)
        {
            setup.CommandText = $"insert into test_posts values ({id}, 1, 'Title {id}', '2000-01-01 00:{id:00}:00', '2000-01-01 00:{7-id:00}:00')";
            setup.ExecuteNonQuery();
        }
        using var db = new CountingDbConnection(inner);
        foreach (var frame in row.GetProperty("frames").EnumerateArray())
        {
            var incoming = frame.GetProperty("cursor");
            var cursor = incoming.ValueKind == JsonValueKind.Null ? null : Cursor.FromEncoded(new Cursor(incoming.EnumerateObject()
                .Where(pair => pair.Name != "_pointsToNextItems").ToDictionary(pair => pair.Name, pair => pair.Value.ValueKind == JsonValueKind.String ? (object?)pair.Value.GetString() : pair.Value.GetInt64()), incoming.GetProperty("_pointsToNextItems").GetBoolean()).Encode());
            var reads = db.ReaderCount;
            var actual = row.GetProperty("kind").GetString() switch
            {
                "custom" => Read<CustomPost>(db, row, cursor),
                "disabled" => Read<DisabledPost>(db, row, cursor),
                _ => Read<Post>(db, row, cursor)
            };
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("array").GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + frame.GetProperty("array") + " Actual: " + JsonSerializer.Serialize(actual));
            Assert.Equal(frame.GetProperty("queries").GetInt32(), db.ReaderCount - reads);
            Assert.Equal(0, db.ScalarCount);
        }
    }
    private static Dictionary<string, object?> Read<T>(CountingDbConnection db, JsonElement row, Cursor? cursor) where T : Model, new()
    {
        var query = Model.Query<T>(db);
        query.QueryBuilder.Select("test_posts.*");
        if (row.GetProperty("joined").GetBoolean()) query.QueryBuilder.Join("test_users", "test_users.id", "=", "test_posts.user_id");
        var column = row.GetProperty("column").GetString();
        if (row.GetProperty("direction").GetString() == "latest") Assert.Same(query, query.Latest(column));
        else Assert.Same(query, query.Oldest(column));
        var page = query.CursorPaginate(row.GetProperty("perPage").GetInt32(), cursor, "after");
        var result = new Dictionary<string, object?>(page.ToDictionary()) { ["data"] = page.Items.Select(model => model["id"]).ToArray() };
        return result;
    }
}
