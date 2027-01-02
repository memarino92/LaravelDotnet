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
public sealed class ConditionExpressionTests
{
    private class Sale : Model { public override string Table => "sales"; public override bool Timestamps => false; }
    private sealed class CustomCondition(string sql) : ISqlConditionExpression
    {
        public string Text { get; set; } = sql;
        public int Reads { get; private set; }
        public string Sql { get { Reads++; return Text; } }
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table sales (id integer primary key, department text, price integer, note text); insert into sales values (1,'A',10,'@p0'),(2,'A',20,'other'),(3,'B',30,'@p0'),(4,'C',null,'other')";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "condition-expressions.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void ConditionSqlBindingsAndHydratedRowsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<Sale>(db);
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("sales");
        var where = row.GetProperty("stage").GetString() == "where"; var or = row.GetProperty("or").GetBoolean(); var minimum = row.GetProperty("minimum").GetInt32();
        if (where) query.Select("id", "department", "price", "note").Where("id", or ? "=" : ">", minimum);
        else query.Select("department").SelectRaw("count(*) as total").SelectRaw("max(price) as peak").GroupBy("department").Having("total", or ? "=" : ">", minimum);
        var condition = new SqlConditionExpression(row.GetProperty("expression").GetString()!);
        if (model)
        {
            if (where) { if (or) Assert.Same(models, models.OrWhere(condition)); else Assert.Same(models, models.Where(condition)); }
            else { if (or) Assert.Same(models, models.OrHaving(condition)); else Assert.Same(models, models.Having(condition)); }
        }
        else if (where) { if (or) Assert.Same(query, query.OrWhere(condition)); else Assert.Same(query, query.Where(condition)); }
        else { if (or) Assert.Same(query, query.OrHaving(condition)); else Assert.Same(query, query.Having(condition)); }
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value is DBNull ? null : p.Value); var bindings = new List<object?>();
        const string tokens = """'(?:''|[^'])*'|"(?:""|[^"])*"|\x60(?:\x60\x60|[^\x60])*\x60|\[[^\]]*\]|--[^\r\n]*|/\*[\s\S]*?\*/|@[A-Za-z_][A-Za-z0-9_]*""";
        var sql = Regex.Replace(command.CommandText, tokens, match => { if (!match.Value.StartsWith('@')) return match.Value; bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        query.OrderBy(where ? "id" : "department");
        var items = model ? JsonSerializer.SerializeToNode(models.Get().Select(p => p.ToDictionary())) : JsonSerializer.SerializeToNode(query.Get(db));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), items));
    }
    [Fact]
    public void CustomConditionSqlIsCapturedOnceAndRejectedBeforeMutation()
    {
        using var db = Database(); var condition = new CustomCondition("price >= 20");
        var query = new SqliteQueryBuilder("sales").Where(condition); var clone = query.Clone(); condition.Text = "1 = 0";
        Assert.Equal(1, condition.Reads); Assert.Equal(2, query.Get(db).Count); Assert.Equal(2, clone.Get(db).Count); Assert.Equal(1, condition.Reads);
        var sql = query.ToSql(); Assert.Throws<ArgumentException>(() => query.Where(new CustomCondition(""))); Assert.Equal(sql, query.ToSql());
        Assert.Throws<ArgumentException>(() => new SqlConditionExpression(""));
    }
    [Fact]
    public void ImportedConditionsPreserveQuotedParameterLikeText()
    {
        using var db = Database();
        var source = new SqliteQueryBuilder("sales").Select("id").Where(new SqlConditionExpression("note = '@p0'")).Where("id", ">", 0);
        var query = new SqliteQueryBuilder("sales").Where("id", ">", 1).WhereIn("id", source); source.Where("id", 1);
        using var command = query.CreateCommand(db); Assert.Equal(2, command.Parameters.Count); Assert.Contains("note = '@p0'", command.CommandText);
        Assert.Equal(3L, Assert.Single(query.Get(db))["id"]);
    }
    [Fact]
    public void ConditionsComposeInNestedWhereAndHavingCallbacks()
    {
        using var db = Database();
        var rows = Model.Query<Sale>(db).Where(q => q.Where(new SqlConditionExpression("price >= 20")).OrWhereNull("price")).Get();
        Assert.Equal(3, rows.Count);
        var groups = Model.Query<Sale>(db).Select("department").SelectRaw("count(*) as total").GroupBy("department")
            .Having(q => q.Having(new SqlConditionExpression("count(*) > 1")).OrHaving("total", 0)).Get();
        Assert.Equal("A", Assert.Single(groups)["department"]);
    }
}
