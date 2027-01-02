using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class ModelClauseTests
{
    private class Sale : Model { public override string Table => "sales"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table sales (id integer primary key, department text, price integer); insert into sales values (1,'Books',10),(2,'Books',20),(3,'Games',30),(4,'Games',40),(5,'Music',null)";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "model-clauses.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static ModelQuery<Sale> Having(ModelQuery<Sale> query, string kind, int minimum) => kind switch
    {
        "value" => query.Having("total", ">=", minimum),
        "or" => query.Having("total", ">", 5).OrHaving("total", ">=", minimum),
        "raw" => query.HavingRaw("total >= ?", minimum),
        "or-raw" => query.HavingRaw("total > ?", 5).OrHavingRaw("total >= ?", minimum),
        "nested" => query.Having(q => q.Having("total", ">=", minimum).OrHaving("peak", ">", 35)),
        "or-nested" => query.Having("total", ">", 5).OrHaving(q => q.Having("total", ">=", minimum).Having("peak", ">", 15)),
        "null" => query.HavingNull("peak"),
        "notnull" => query.HavingNotNull("peak"),
        "or-null" => query.Having("total", ">", 5).OrHavingNull("peak"),
        "or-notnull" => query.Having("total", ">", 5).OrHavingNotNull("peak"),
        "between" => query.HavingBetween("total", minimum, 2),
        "notbetween" => query.HavingNotBetween("total", minimum, 2),
        "or-between" => query.Having("total", ">", 5).OrHavingBetween("total", minimum, 2),
        "or-notbetween" => query.Having("total", ">", 5).OrHavingNotBetween("total", minimum, 2),
        _ => throw new ArgumentException("Unknown native HAVING scenario.", nameof(kind))
    };
    [Theory, MemberData(nameof(Cases))]
    public void ModelClausesMatchNativeSqlBindingsAttributesAndPaginationCounts(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var query = Model.Query<Sale>(db).Select("department").SelectRaw("count(*) as total").SelectRaw("max(price) as peak").Where("id", ">", 0);
        if (row.GetProperty("group").GetString() == "group") Assert.Same(query, query.GroupBy("department")); else Assert.Same(query, query.GroupByRaw("department || ?", ""));
        Assert.Same(query, Having(query, row.GetProperty("having").GetString()!, row.GetProperty("minimum").GetInt32()));
        switch (row.GetProperty("order").GetString())
        {
            case "desc": Assert.Same(query, query.OrderByDesc("department")); break;
            case "raw": Assert.Same(query, query.OrderByRaw("department || ? desc", "")); break;
            default: Assert.Same(query, query.OrderByRaw("department || ? desc", "discard").Reorder("department")); break;
        }
        using var command = query.QueryBuilder.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value); var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), JsonSerializer.SerializeToNode(query.Get().Select(p => p.ToDictionary()))));
        Assert.Equal(row.GetProperty("count").GetInt64(), query.QueryBuilder.GetCountForPagination(db));
    }
    [Fact]
    public void DistinctRandomOrderingAndParameterlessReorderRemainFluent()
    {
        using var db = Database();
        var distinct = Model.Query<Sale>(db).Select("department").Distinct().OrderBy("department").Get();
        Assert.Equal(new object?[] { "Books", "Games", "Music" }, distinct.Select(p => p["department"]));
        var random = Model.Query<Sale>(db).InRandomOrder().Get();
        Assert.Equal(new object?[] { 1L, 2L, 3L, 4L, 5L }, random.Select(p => p["id"]).OrderBy(p => p));
        var query = Model.Query<Sale>(db).OrderByRaw("id + ?", 99).Reorder().OrderByDesc("id");
        using var command = query.QueryBuilder.CreateCommand(db); Assert.Empty(command.Parameters.Cast<DbParameter>());
        Assert.Equal(5L, query.Get()[0]["id"]);
        var grouped = Model.Query<Sale>(db).Select("department").SelectRaw("count(*) as total").GroupBy("department").HavingRaw("total > 1").OrHavingRaw("total < 0");
        Assert.Equal(2, grouped.Get().Count);
    }
}
