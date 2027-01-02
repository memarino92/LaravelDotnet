using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class SubqueryOrderingTests
{
    private class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private class Login : Model { public override string Table => "logins"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key); create table logins (id integer primary key, user_id integer, created_at text, active integer); insert into users values (1),(2),(3),(4); insert into logins values (1,1,'2020-01-01',1),(2,1,'2023-01-01',0),(3,2,'2021-01-01',1),(4,3,'2022-01-01',1)";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "subquery-ordering.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static void Configure(SqliteQueryBuilder source, string shape)
    {
        if (shape == "nested") source.FromSub(new SqliteQueryBuilder("logins").Where("active", 1), "logins");
        else source.From("logins");
        source.Select("created_at").WhereColumn("user_id", "users.id");
        if (shape == "active") source.Where("active", 1);
        source.OrderByDesc("created_at").Limit(1);
    }
    [Theory, MemberData(nameof(Cases))]
    public void SubqueryOrderingSqlBindingsRowsAndCountsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var db = Database(); var models = Model.Query<User>(db); var model = row.GetProperty("kind").GetString() == "model";
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("users"); query.Where("users.id", ">", row.GetProperty("minimum").GetInt32());
        var shape = row.GetProperty("shape").GetString()!; var direction = row.GetProperty("direction").GetString()!;
        var source = new SqliteQueryBuilder(); Configure(source, shape);
        var sourceKind = row.GetProperty("sourceKind").GetString();
        if (sourceKind == "model")
        {
            var child = Model.Query<Login>(db); Configure(child.QueryBuilder, shape);
            if (model) { if (direction == "helper-desc") models.OrderByDesc(child); else models.OrderBy(child, direction); }
            else { if (direction == "helper-desc") query.OrderByDesc(child.ToBase()); else query.OrderBy(child.ToBase(), direction); }
        }
        else if (sourceKind == "callback")
        {
            Action<SqliteQueryBuilder> configure = q => Configure(q, shape);
            if (model) { if (direction == "helper-desc") models.OrderByDesc(configure); else models.OrderBy(configure, direction); }
            else { if (direction == "helper-desc") query.OrderByDesc(configure); else query.OrderBy(configure, direction); }
        }
        else if (model) { if (direction == "helper-desc") models.OrderByDesc(source); else models.OrderBy(source, direction); }
        else { if (direction == "helper-desc") query.OrderByDesc(source); else query.OrderBy(source, direction); }
        query.OrderBy("users.id");
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value);
        var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        var ids = model ? models.Get().Select(p => Convert.ToInt64(p["id"])) : query.Get(db).Select(p => Convert.ToInt64(p["id"]));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(v => v.GetInt64()), ids);
        Assert.Equal(row.GetProperty("count").GetInt64(), query.GetCountForPagination(db));
    }
    [Fact]
    public void OrderSourcesSnapshotCloneAndReorderWithoutRetainingBindings()
    {
        using var db = Database();
        var source = new SqliteQueryBuilder().SelectRaw("case when users.id = ? then ? else ? end", 2, 0, 1);
        var query = new SqliteQueryBuilder("users").OrderBy(source).OrderBy("id"); var clone = query.Clone();
        source.SelectRaw("'changed'");
        Assert.Equal(new object?[] { 2L, 1L, 3L, 4L }, query.Get(db).Select(p => p["id"]));
        Assert.Equal(new object?[] { 2L, 1L, 3L, 4L }, clone.Get(db).Select(p => p["id"]));
        Assert.Throws<ArgumentException>(() => query.OrderBy(new SqliteQueryBuilder().SelectRaw("?", "unused"), "invalid"));
        query.Reorder("id", "desc"); using var command = query.CreateCommand(db); Assert.Empty(command.Parameters.Cast<DbParameter>());
        Assert.Equal(new object?[] { 4L, 3L, 2L, 1L }, query.Get(db).Select(p => p["id"]));
        Assert.Equal(4, clone.GetCountForPagination(db));
        Assert.Equal(4, clone.Count(db));
    }
    [Fact]
    public void CompoundOrdersKeepTheirOwnBindingsAndCanBeClearedForPaginationCounts()
    {
        using var db = Database();
        var query = new SqliteQueryBuilder("users").Where("id", 1).UnionAll(new SqliteQueryBuilder("users").Where("id", 2))
            .OrderBy(new SqliteQueryBuilder().SelectRaw("?", 7));
        using var command = query.CreateCommand(db);
        Assert.Contains("order by (select @uo0) asc", command.CommandText);
        Assert.Equal(7, command.Parameters["@uo0"].Value);
        Assert.Equal(2, query.GetCountForPagination(db));
        query.Reorder("id");
        Assert.Equal(new object?[] { 1L, 2L }, query.Get(db).Select(p => p["id"]));
    }
}
