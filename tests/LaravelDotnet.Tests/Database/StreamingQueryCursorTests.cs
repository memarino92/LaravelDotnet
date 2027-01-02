using System.Data;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class StreamingQueryCursorTests
{
    private sealed class Record : Model
    {
        public override string Table => "records";
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string> { ["created_at"] = "datetime" };
    }
    private sealed class Note : Model { public override string Table => "notes"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table records (id integer primary key, team integer, name text, created_at text, deleted_at text); create table notes (id integer primary key, record_id integer)"; command.ExecuteNonQuery();
        for (var id = 1; id <= 5; id++)
        {
            command.CommandText = $"insert into records values ({id},{id%2},{(id==5?"null":"'record"+id+"'")},'2000-01-01 00:00:00',{(id==3?"'2000-01-01 00:00:00'":"null")}); insert into notes values ({id},{id})"; command.ExecuteNonQuery();
        }
        return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "streaming-query-cursors.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static void Configure(SqliteQueryBuilder query, JsonElement row)
    {
        query.Where("id", "<=", row.GetProperty("maximum").GetInt32()).Select("id", "team", "name", "created_at").OrderBy("id").Offset(row.GetProperty("offset").GetInt64());
        if (row.GetProperty("limit").ValueKind != JsonValueKind.Null) query.Limit(row.GetProperty("limit").GetInt64());
        if (row.GetProperty("shape").GetString() == "group") query.GroupLimit(1, "team");
    }
    [Theory, MemberData(nameof(Cases))]
    public void StreamedRowsAndModelHydrationMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var inner = Database(); using var db = new CountingDbConnection(inner);
        var kind = row.GetProperty("kind").GetString(); var shape = row.GetProperty("shape").GetString();
        var loaded = new List<bool>(); IEnumerable<IReadOnlyDictionary<string, object?>> stream;
        if (kind == "raw")
        {
            var query = new SqliteQueryBuilder("records");
            if (shape == "union") query.Where("id", "<=", 2).UnionAll(new SqliteQueryBuilder("records").Where("id", ">", 2).Where("id", "<=", row.GetProperty("maximum").GetInt32()).Select("id", "team", "name", "created_at"));
            if (shape == "subquery") query.FromSub(new SqliteQueryBuilder("records").Where("id", ">", 1), "records");
            Configure(query, row); stream = query.Cursor(db);
        }
        else
        {
            var query = Model.Query<Record>(db); if (kind == "all") query.WithTrashed(); if (kind == "eager") query.WithHasMany<Note>("notes");
            if (shape == "union")
            {
                query.Where("id", "<=", 2); var arm = Model.Query<Record>(db).Where("id", ">", 2).Where("id", "<=", row.GetProperty("maximum").GetInt32()); if (kind == "all") arm.WithTrashed();
                arm.QueryBuilder.Select("id", "team", "name", "created_at"); query.UnionAll(arm);
            }
            if (shape == "subquery") query.FromSub(new SqliteQueryBuilder("records").Where("id", ">", 1), "records");
            Configure(query.QueryBuilder, row);
            stream = query.Cursor().Select(model => { Assert.True(model.Exists); loaded.Add(model.RelationLoaded("notes")); return model.ToDictionary(); });
        }
        var before = db.ReaderCount; var take = row.GetProperty("take").GetInt32(); var items = (take == 0 ? stream : stream.Take(take)).ToArray();
        var actual = new { items, before, queries = db.ReaderCount, loaded };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("expected").GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + row.GetProperty("expected") + " Actual: " + JsonSerializer.Serialize(actual));
        Assert.Equal(0, db.ScalarCount);
    }
    [Fact]
    public void CursorReadsOnlyRequestedRowsAndReleasesItsReaderOnEarlyDisposal()
    {
        using var db = Database(); var observed = 0;
        db.CreateFunction<long, long>("observe", value => { observed++; return value; });
        var query = new SqliteQueryBuilder("records").SelectRaw("observe(id) as id"); var stream = query.Cursor(db);
        Assert.Equal(0, observed); Assert.Single(stream.Take(1)); Assert.Equal(1, observed);
        Assert.Equal(5, stream.Count()); Assert.Equal(6, observed);
        using var drop = db.CreateCommand(); drop.CommandText = "drop table records"; drop.ExecuteNonQuery(); Assert.Equal(ConnectionState.Open, db.State);
    }
    [Fact]
    public void ConsumerExceptionsDisposeTheReaderWithoutClosingTheCallerTransaction()
    {
        using var db = Database(); using var transaction = db.BeginTransaction(); var expected = new InvalidOperationException("consumer");
        var stream = new SqliteQueryBuilder("records").Cursor(db, transaction);
        var actual = Assert.Throws<InvalidOperationException>(() => { foreach (var row in stream) { _ = row; throw expected; } }); Assert.Same(expected, actual);
        using var drop = db.CreateCommand(); drop.Transaction = transaction; drop.CommandText = "drop table records"; drop.ExecuteNonQuery();
        Assert.Equal(ConnectionState.Open, db.State); transaction.Rollback(); Assert.Equal(5L, new SqliteQueryBuilder("records").Count(db));
    }
    [Fact]
    public void CursorInitializesDefaultSelectionAndPreservesIndependentRows()
    {
        using var db = Database(); var query = new SqliteQueryBuilder("records"); var stream = query.Cursor(db); query.AddSelect("id");
        Assert.Equal("select *, \"id\" from \"records\"", query.ToSql());
        var items = stream.ToArray(); Assert.Equal(1L, items[0]["id"]); Assert.Equal(5L, items[^1]["id"]); Assert.Null(items[^1]["name"]);
        Assert.NotSame(items[0], items[^1]);
    }

    [Fact]
    public void GroupWindowReadsKeepTheOrdinaryInnerLimit()
    {
        using var db = Database(); var query = new SqliteQueryBuilder("records").Select("id", "team").OrderBy("id").GroupLimit(1, "team").Limit(0);
        Assert.Empty(query.Get(db)); query.Limit(2);
        var row = Assert.Single(query.Get(db)); Assert.Equal(2L, row["id"]); Assert.False(row.ContainsKey("laravel_row"));
        var streamed = Assert.Single(query.Cursor(db)); Assert.Equal(2L, streamed["id"]); Assert.Equal(1L, streamed["laravel_row"]);
    }
}
