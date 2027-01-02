using System.Text.Json;
using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class BeforeQueryTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "before-query.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key, name text); insert into users values (1,'one'),(2,'two'),(3,'three')";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedLaravelLifecycle(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        var operation = row.GetProperty("operation").GetString()!; var threshold = row.GetProperty("threshold").GetInt32();
        using var db = Database(); var calls = new List<string>();
        var query = new SqliteQueryBuilder().BeforeQuery(q => { calls.Add("from"); q.From("users"); });
        if (operation is not ("insert" or "ignore" or "id" or "using" or "upsert" or "empty-insert"))
            query.BeforeQuery(q => { calls.Add("where"); q.Where("id", ">=", threshold); });
        var values = new Dictionary<string, object?> { ["id"] = 4, ["name"] = "four" };
        object? result; int? deferred = null;
        switch (operation)
        {
            case "sql": result = query.ToSql().Replace("@p0", "?"); break;
            case "get": result = query.Get(db).Select(r => r["id"]).ToArray(); break;
            case "first": result = query.First(db)!["id"]; break;
            case "exists": result = query.Exists(db); break;
            case "count": result = query.Count(db); break;
            case "pagination-count": result = query.GetCountForPagination(db); break;
            case "cursor": var cursor = query.Cursor(db); deferred = calls.Count; result = cursor.Select(r => r["id"]).ToArray(); break;
            case "clone": result = query.Clone().Get(db).Select(r => r["id"]).ToArray(); break;
            case "apply": query.ApplyBeforeQueryCallbacks(); query.ApplyBeforeQueryCallbacks(); result = query.Get(db).Select(r => r["id"]).ToArray(); break;
            case "insert": result = query.Insert(db, values); break;
            case "ignore": result = query.InsertOrIgnore(db, values); break;
            case "id": result = query.InsertGetId(db, new Dictionary<string, object?> { ["name"] = "four" }); break;
            case "using": result = query.InsertUsing(db, ["id", "name"], new SqliteQueryBuilder().SelectRaw("4, 'four'")); break;
            case "upsert": result = query.Upsert(db, [values], ["id"], ["name"]); break;
            case "update": result = query.Update(db, new Dictionary<string, object?> { ["name"] = "changed" }); break;
            case "delete": result = query.Delete(db); break;
            case "empty-insert": result = query.Insert(db, new Dictionary<string, object?>()); break;
            default: throw new InvalidOperationException(operation);
        }
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("result")), JsonSerializer.Serialize(result));
        Assert.Equal(row.GetProperty("calls").EnumerateArray().Select(x => x.GetString()), calls);
        Assert.Equal(row.GetProperty("pending").GetInt32(), query.BeforeQueryCallbacks.Count);
        Assert.Equal(row.GetProperty("deferred").ValueKind == JsonValueKind.Null ? null : row.GetProperty("deferred").GetInt32(), deferred);
        var actualRows = JsonSerializer.SerializeToElement(new SqliteQueryBuilder("users").OrderBy("id").Get(db));
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("rows")), actualRows.GetRawText());
    }
    [Fact]
    public void SuccessDropsCallbacksRegisteredDuringSnapshotAndFailureRetainsQueue()
    {
        var query = new SqliteQueryBuilder("users"); var calls = 0; var fail = true;
        query.BeforeQuery(q => { calls++; q.BeforeQuery(_ => calls += 100); if (fail) throw new InvalidOperationException("retry"); });
        Assert.Throws<InvalidOperationException>(() => query.ToSql()); Assert.Equal(2, query.BeforeQueryCallbacks.Count);
        fail = false; query.ToSql(); Assert.Equal(102, calls); Assert.Empty(query.BeforeQueryCallbacks);
        query.ToSql(); Assert.Equal(102, calls);
    }
    [Fact]
    public void RejectsRecursiveCompilationAndAggregateExecutionWithoutLosingCallbacks()
    {
        using var db = Database();
        var query = new SqliteQueryBuilder("users").BeforeQuery(q => q.ToSql());
        Assert.Throws<InvalidOperationException>(() => query.ToSql()); Assert.Single(query.BeforeQueryCallbacks);
        var aggregate = new SqliteQueryBuilder("users").BeforeQuery(q => q.Count(db));
        Assert.Throws<InvalidOperationException>(() => aggregate.Count(db)); Assert.Single(aggregate.BeforeQueryCallbacks);
    }
    [Fact]
    public void ProjectionMutationsRunBeforeGetChoosesColumns()
    {
        using var db = Database();
        var query = new SqliteQueryBuilder("users").BeforeQuery(q => q.Select("name"));
        Assert.All(query.Get(db), row => Assert.Equal(["name"], row.Keys));
        Assert.Throws<ArgumentNullException>(() => query.BeforeQuery(null!));
    }
}
