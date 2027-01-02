using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class ChunkedQueryReadTests
{
    private sealed class Record : Model { public override string Table => "records"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table records (id integer primary key, name text); insert into records values (1,'record1'),(2,'record2'),(3,'record3'),(4,'record4'),(5,'record5')";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "chunked-query-reads.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void BoundedBatchReadsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var inner = Database(); using var db = new CountingDbConnection(inner);
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<Record>(db);
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("records").OrderBy("id");
        query.Where("id", "<=", row.GetProperty("maximum").GetInt32()).Offset(row.GetProperty("offset").GetInt64());
        if (row.GetProperty("limit").ValueKind != JsonValueKind.Null) query.Limit(row.GetProperty("limit").GetInt64());
        var size = row.GetProperty("size").GetInt32(); var stop = row.GetProperty("stop").GetInt32(); var seen = new List<object>(); object value;
        bool Batch(IReadOnlyList<object?> ids, int page) { seen.Add(new { page, ids }); return stop == 0 || page < stop; }
        bool Item(object? id, int key) { seen.Add(new { id, key }); return stop == 0 || seen.Count < stop; }
        switch (row.GetProperty("mode").GetString())
        {
            case "chunk": value = model ? models.Chunk(size, (items, page) => Batch(items.Select(item => item["id"]).ToArray(), page))
                : query.Chunk(db, size, (items, page) => Batch(items.Select(item => item["id"]).ToArray(), page)); break;
            case "each": value = model ? models.Each((item, key) => Item(item["id"], key), size) : query.Each(db, (item, key) => Item(item["id"], key), size); break;
            case "map": value = model ? models.ChunkMap(item => (long)item["id"]! * 10, size) : query.ChunkMap(db, item => (long)item["id"]! * 10, size); break;
            default:
                var stream = model ? models.Lazy(size).Select(item => item["id"]) : query.Lazy(db, size).Select(item => item["id"]);
                Assert.Equal(0, db.ReaderCount); value = (stop == 0 ? stream : stream.Take(stop)).ToArray(); break;
        }
        var actual = new { seen, value, queries = db.ReaderCount, limit = query.GetLimit(), offset = query.GetOffset() };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("expected").GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + row.GetProperty("expected") + " Actual: " + JsonSerializer.Serialize(actual));
        Assert.Equal(0, db.ScalarCount);
    }
    [Fact]
    public void LazyEnumerationDefersReadsDisposesBatchesAndCapturesInitialBounds()
    {
        using var inner = Database(); using var db = new CountingDbConnection(inner);
        var query = new SqliteQueryBuilder("records").OrderBy("id").Offset(1).Limit(3);
        var stream = query.Lazy(db, 2); Assert.Equal(0, db.ReaderCount);
        Assert.Equal(2L, Assert.Single(stream.Take(1))["id"]); Assert.Equal(1, db.ReaderCount);
        Assert.Equal(new object?[] { 2L, 3L, 4L }, stream.Select(item => item["id"])); Assert.Equal(3, db.ReaderCount);
        Assert.Equal(new object?[] { 2L, 3L, 4L }, stream.Select(item => item["id"])); Assert.Equal(5, db.ReaderCount);
    }
    [Fact]
    public void CallbackExceptionsKeepIdentityAndAllowNestedReads()
    {
        using var db = Database(); var error = new InvalidOperationException("callback");
        var query = new SqliteQueryBuilder("records").OrderBy("id");
        var thrown = Assert.Throws<InvalidOperationException>(() => query.Chunk(db, 2, (_, _) =>
        {
            using var command = db.CreateCommand(); command.CommandText = "select count(*) from records"; Assert.Equal(5L, command.ExecuteScalar()); throw error;
        }));
        Assert.Same(error, thrown);
    }
    [Fact]
    public void InvalidSizesAndMissingRawOrderingFailBeforeReads()
    {
        using var inner = Database(); using var db = new CountingDbConnection(inner); var raw = new SqliteQueryBuilder("records");
        Assert.Throws<InvalidOperationException>(() => raw.Chunk(db, 0, (_, _) => true));
        Assert.Throws<InvalidOperationException>(() => raw.Lazy(db));
        Assert.Throws<ArgumentOutOfRangeException>(() => raw.Lazy(db, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Model.Query<Record>(db).Chunk(-1, (_, _) => true));
        Assert.Throws<ArgumentOutOfRangeException>(() => Model.Query<Record>(db).Lazy(0));
        Assert.Equal(0, db.ReaderCount);
    }

    [Fact]
    public void CompoundAndSubquerySourcesRetainTheirBatchBounds()
    {
        using var db = Database();
        var source = new SqliteQueryBuilder("records").Where("id", "<=", 2).UnionAll(new SqliteQueryBuilder("records").Where("id", ">", 2));
        var compound = source.Clone().OrderBy("id").Offset(1).Limit(3); var ids = new List<object?>();
        Assert.True(compound.Chunk(db, 2, (items, _) => { ids.AddRange(items.Select(item => item["id"])); return true; }));
        Assert.Equal(new object?[] { 2L, 3L, 4L }, ids);
        var derived = new SqliteQueryBuilder("records").FromSub(source, "r").OrderBy("r.id").Offset(1).Limit(3);
        Assert.Equal(ids, derived.Lazy(db, 2).Select(item => item["id"]));
    }

    private sealed class Note : Model { public override string Table => "notes"; public override bool Timestamps => false; }
    [Fact]
    public void ModelBatchesEagerLoadOnlyFetchedChunks()
    {
        using var inner = Database(); using var setup = inner.CreateCommand();
        setup.CommandText = "create table notes (id integer primary key, record_id integer); insert into notes select id,id from records"; setup.ExecuteNonQuery();
        using var db = new CountingDbConnection(inner);
        var query = Model.Query<Record>(db).WithHasMany<Note>("notes");
        Assert.False(query.Chunk(2, (items, page) =>
        {
            Assert.Equal(2, items.Count);
            foreach (var item in items) Assert.Equal(item["id"], Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<Note>>(item.GetRelation("notes")))["record_id"]);
            return page < 2;
        }));
        Assert.Equal(4, db.ReaderCount); Assert.Equal(0, db.ScalarCount);
    }

    [Fact]
    public void ModelBatchReadsUseTheCallerTransaction()
    {
        using var db = Database(); using var transaction = db.BeginTransaction(); using var insert = db.CreateCommand(); insert.Transaction = transaction;
        insert.CommandText = "insert into records values (6,'transaction')"; insert.ExecuteNonQuery();
        var mapped = Model.Query<Record>(db, transaction).Where("id", ">", 4).ChunkMap(item => item["id"], 1);
        Assert.Equal(new object?[] { 5L, 6L }, mapped); transaction.Rollback();
        Assert.Equal(new object?[] { 5L }, Model.Query<Record>(db).Where("id", ">", 4).Lazy(1).Select(item => item["id"]));
    }
}
