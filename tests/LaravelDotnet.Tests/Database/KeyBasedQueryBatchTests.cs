using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class KeyBasedQueryBatchTests
{
    private class Record : Model { public override string Table => "records"; public override bool Timestamps => false; }
    private sealed class TextRecord : Record
    {
        public override string Table => "tokens";
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string> { ["id"] = "integer" };
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table records (id integer primary key, name text); insert into records values (1,'record1'),(2,'record2'),(3,'record3'),(4,'record4'),(5,'record5'); create table tokens (id text primary key, name text); insert into tokens values ('01','token01'),('02','token02'),('10','token10'),('20','token20'),('30','token30')";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "key-based-query-batches.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static (string? Column, string Key) Configure(SqliteQueryBuilder query, JsonElement row)
    {
        var shape = row.GetProperty("shape").GetString();
        query.Where("id", "<=", shape is "text" or "mutate" ? (object)"30" : row.GetProperty("maximum").GetInt32()).Offset(row.GetProperty("offset").GetInt64());
        if (row.GetProperty("limit").ValueKind != JsonValueKind.Null) query.Limit(row.GetProperty("limit").GetInt64());
        if (shape == "alias") { query.Select("id as rid", "name"); return ("records.id", "rid"); }
        if (shape == "missing") query.Select("name");
        return (null, "id");
    }
    [Theory, MemberData(nameof(Cases))]
    public void KeyBatchingAndRawOriginalKeysMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var inner = Database(); using var db = new CountingDbConnection(inner);
        if (row.GetProperty("kind").GetString() == "model")
        {
            if (row.GetProperty("shape").GetString() is "text" or "mutate") Models<TextRecord>(db, row);
            else Models<Record>(db, row);
            return;
        }
        var query = new SqliteQueryBuilder(row.GetProperty("shape").GetString() == "text" ? "tokens" : "records");
        var (column, key) = Configure(query, row); var alias = column is null ? null : key;
        Verify(db, row, query, () => 0,
            (descending, size, callback) => descending ? query.ChunkByIdDesc(db, size, callback, column, alias) : query.OrderedChunkById(db, size, callback, column, alias),
            (callback, size) => query.EachById(db, callback, size, column, alias),
            (descending, size) => descending ? query.LazyByIdDesc(db, size, column, alias) : query.LazyById(db, size, column, alias),
            item => item.GetValueOrDefault(key), _ => { });
    }
    private static void Models<T>(CountingDbConnection db, JsonElement row) where T : Model, new()
    {
        var query = Model.Query<T>(db); var (column, key) = Configure(query.QueryBuilder, row); var alias = column is null ? null : key;
        var clones = 0; query.OnClone(_ => clones++);
        Verify(db, row, query.QueryBuilder, () => clones,
            (descending, size, callback) => descending ? query.ChunkByIdDesc(size, callback, column, alias) : query.OrderedChunkById(size, callback, column, alias),
            (callback, size) => query.EachById(callback, size, column, alias),
            (descending, size) => descending ? query.LazyByIdDesc(size, column, alias) : query.LazyById(size, column, alias),
            item => item[key], item => item["id"] = 999);
    }
    private static void Verify<T>(CountingDbConnection db, JsonElement row, SqliteQueryBuilder query, Func<int> clones,
        Func<bool, int, Func<IReadOnlyList<T>, int, bool>, bool> chunk,
        Func<Func<T, long, bool>, int, bool> each, Func<bool, int, IEnumerable<T>> lazy, Func<T, object?> getValue, Action<T> mutate)
    {
        var seen = new List<object>(); object? value = null; string? error = null;
        var mode = row.GetProperty("mode").GetString()!; var size = row.GetProperty("size").GetInt32(); var stop = row.GetProperty("stop").GetInt32(); var change = row.GetProperty("shape").GetString() == "mutate";
        try
        {
            if (mode == "each") value = each((item, key) => { seen.Add(new { id = getValue(item), key }); if (change) mutate(item); return stop == 0 || seen.Count < stop; }, size);
            else if (mode.StartsWith("lazy", StringComparison.Ordinal))
            {
                var stream = lazy(mode == "lazy-desc", size); Assert.Equal(0, db.ReaderCount); Assert.Equal(0, clones());
                value = (stop == 0 ? stream : stream.Take(stop)).Select(item => { var id = getValue(item); if (change) mutate(item); return id; }).ToArray();
            }
            else value = chunk(mode == "desc", size, (items, page) =>
            {
                seen.Add(new { page, ids = items.Select(getValue).ToArray() }); if (change) foreach (var item in items) mutate(item);
                return stop == 0 || page < stop;
            });
        }
        catch (InvalidOperationException exception) when (row.GetProperty("expected").GetProperty("error").ValueKind == JsonValueKind.String) { error = exception.Message; }
        var actual = new { seen, value, error, queries = db.ReaderCount, clones = clones(), limit = query.GetLimit(), offset = query.GetOffset() };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("expected").GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + row.GetProperty("expected") + " Actual: " + JsonSerializer.Serialize(actual));
        Assert.Equal(0, db.ScalarCount);
    }
    [Fact]
    public void RawOriginalAccessBypassesCastsAndAttributeMutations()
    {
        using var db = Database(); var model = Model.Query<TextRecord>(db).Find("01")!;
        Assert.Equal(1L, model.GetOriginal("id")); Assert.Equal("01", model.GetRawOriginal("id"));
        model["id"] = 999; Assert.Equal("01", model.GetRawOriginal("id")); Assert.Equal("01", model.GetRawOriginal()["id"]);
        Assert.Equal("fallback", model.GetRawOriginal("missing", "fallback"));
    }
    [Fact]
    public void KeyBatchClonesIsolateCallbackConstraintsFromTheOriginalQuery()
    {
        using var db = Database(); var clones = 0;
        var query = Model.Query<Record>(db).OnClone(clone => { clones++; clone.Where("id", "<", 5); }); var original = query.QueryBuilder.ToSql(); var ids = new List<object?>();
        Assert.True(query.ChunkById(2, (items, _) => { ids.AddRange(items.Select(item => item["id"])); return true; }));
        Assert.Equal(new object?[] { 1L, 2L, 3L, 4L }, ids); Assert.Equal(3, clones); Assert.Equal(original, query.QueryBuilder.ToSql()); Assert.Equal(5, query.Get().Count);
    }
    [Fact]
    public void KeyChunksAllowDeletingProcessedRowsWithinTheCallerTransaction()
    {
        using var db = Database(); using var transaction = db.BeginTransaction(); var source = new SqliteQueryBuilder("records"); var sql = source.ToSql(); var ids = new List<object?>();
        Assert.True(source.ChunkById(db, 2, (items, _) =>
        {
            var keys = items.Select(item => item["id"]).ToArray(); ids.AddRange(keys);
            new SqliteQueryBuilder("records").WhereIn("id", keys).Delete(db, transaction: transaction); return true;
        }, transaction: transaction));
        Assert.Equal(new object?[] { 1L, 2L, 3L, 4L, 5L }, ids); Assert.Equal(sql, source.ToSql()); transaction.Rollback(); Assert.Equal(5L, source.Count(db));
    }

    [Fact]
    public void UnionResultsUseAnOuterSubqueryForProgressingKeyTraversal()
    {
        using var inner = Database(); using var db = new CountingDbConnection(inner);
        var union = new SqliteQueryBuilder("records").Where("id", "<=", 2).UnionAll(new SqliteQueryBuilder("records").Where("id", ">", 2));
        Assert.Throws<InvalidOperationException>(() => union.ChunkById(db, 2, (_, _) => true));
        Assert.Throws<InvalidOperationException>(() => Model.Query<Record>(db).UnionAll(new SqliteQueryBuilder("records")).LazyById());
        Assert.Equal(0, db.ReaderCount);
        var source = new SqliteQueryBuilder("records").FromSub(union, "records");
        Assert.Equal(new object?[] { 5L, 4L, 3L, 2L, 1L }, source.LazyByIdDesc(db, 2).Select(row => row["id"]));
    }
}
