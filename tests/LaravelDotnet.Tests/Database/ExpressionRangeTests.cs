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
public sealed class ExpressionRangeTests
{
    private class Range : Model { public override string Table => "ranges"; public override bool Timestamps => false; }
    private sealed class ScopedRange : Range { public static void Boot() => AddGlobalScope<ScopedRange>("selected", q => q.Where("id", 2)); }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table ranges (id integer primary key, score integer, min_value integer, max_value integer, start_at text, end_at text); insert into ranges values (1,3,1,5,'2020-01-01 00:00:00','2020-01-02 00:00:00'),(2,7,5,10,'2020-01-02 00:00:00','2020-01-03 00:00:00'),(3,8,null,10,null,'2020-01-02 00:00:00'),(4,6,10,5,'2020-01-03 00:00:00','2020-01-01 00:00:00')";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "expression-ranges.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static (object Lower, object Upper) Bounds(string kind) =>
        (kind switch { "expressions" or "mixed-lower" => new SqlExpression("min_value + 1"), "constants" => new SqlExpression("1"), "dates" => (object)"start_at", _ => "min_value" },
         kind switch { "expressions" or "mixed-upper" => new SqlExpression("max_value + 1"), "constants" => new SqlExpression("2"), "dates" => (object)"end_at", _ => "max_value" });
    private static SqliteQueryBuilder ApplyColumn(SqliteQueryBuilder query, bool or, bool not, object operand, object lower, object upper) => (or, not) switch
    {
        (false, false) => query.WhereBetweenColumns(operand, lower, upper),
        (false, true) => query.WhereNotBetweenColumns(operand, lower, upper),
        (true, false) => query.OrWhereBetweenColumns(operand, lower, upper),
        (true, true) => query.OrWhereNotBetweenColumns(operand, lower, upper),
    };
    private static SqliteQueryBuilder ApplyCallback(SqliteQueryBuilder query, bool or, bool not, Action<SqliteQueryBuilder> operand, object lower, object upper) => (or, not) switch
    {
        (false, false) => query.WhereBetweenColumnsSubquery(operand, lower, upper),
        (false, true) => query.WhereNotBetweenColumnsSubquery(operand, lower, upper),
        (true, false) => query.OrWhereBetweenColumnsSubquery(operand, lower, upper),
        (true, true) => query.OrWhereNotBetweenColumnsSubquery(operand, lower, upper),
    };
    private static SqliteQueryBuilder ApplyValue(SqliteQueryBuilder query, bool or, bool not, object? operand, object lower, object upper) => (or, not) switch
    {
        (false, false) => query.WhereValueBetween(operand, lower, upper),
        (false, true) => query.WhereValueNotBetween(operand, lower, upper),
        (true, false) => query.OrWhereValueBetween(operand, lower, upper),
        (true, true) => query.OrWhereValueNotBetween(operand, lower, upper),
    };
    private static ModelQuery<Range> ApplyColumn(ModelQuery<Range> query, bool or, bool not, object operand, object lower, object upper) => (or, not) switch
    {
        (false, false) => query.WhereBetweenColumns(operand, lower, upper),
        (false, true) => query.WhereNotBetweenColumns(operand, lower, upper),
        (true, false) => query.OrWhereBetweenColumns(operand, lower, upper),
        (true, true) => query.OrWhereNotBetweenColumns(operand, lower, upper),
    };
    private static ModelQuery<Range> ApplyCallback(ModelQuery<Range> query, bool or, bool not, Action<SqliteQueryBuilder> operand, object lower, object upper) => (or, not) switch
    {
        (false, false) => query.WhereBetweenColumnsSubquery(operand, lower, upper),
        (false, true) => query.WhereNotBetweenColumnsSubquery(operand, lower, upper),
        (true, false) => query.OrWhereBetweenColumnsSubquery(operand, lower, upper),
        (true, true) => query.OrWhereNotBetweenColumnsSubquery(operand, lower, upper),
    };
    private static ModelQuery<Range> ApplyValue(ModelQuery<Range> query, bool or, bool not, object? operand, object lower, object upper) => (or, not) switch
    {
        (false, false) => query.WhereValueBetween(operand, lower, upper),
        (false, true) => query.WhereValueNotBetween(operand, lower, upper),
        (true, false) => query.OrWhereValueBetween(operand, lower, upper),
        (true, true) => query.OrWhereValueNotBetween(operand, lower, upper),
    };
    [Theory, MemberData(nameof(Cases))]
    public void ExpressionRangeSqlBindingsAndRowsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<Range>(db);
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("ranges");
        var or = row.GetProperty("or").GetBoolean(); var not = row.GetProperty("not").GetBoolean(); query.Where("id", or ? "=" : ">", or ? 2 : 0);
        var (lower, upper) = Bounds(row.GetProperty("bounds").GetString()!); var input = row.GetProperty("input").GetString();
        if (row.GetProperty("family").GetString() == "column")
        {
            if (input == "callback")
            {
                Action<SqliteQueryBuilder> callback = q => q.SelectRaw("?", 7);
                if (model) Assert.Same(models, ApplyCallback(models, or, not, callback, lower, upper)); else Assert.Same(query, ApplyCallback(query, or, not, callback, lower, upper));
            }
            else
            {
                object operand = input switch
                {
                    "expression" => new SqlExpression("score + 1"),
                    "builder" => new SqliteQueryBuilder("ranges").Select("score").Where("id", 2).OrderByDesc("id").Limit(1),
                    "model" => Model.Query<ScopedRange>(db).Select("score").Where("score", ">", 0),
                    _ => "score"
                };
                if (model) Assert.Same(models, ApplyColumn(models, or, not, operand, lower, upper)); else Assert.Same(query, ApplyColumn(query, or, not, operand, lower, upper));
            }
        }
        else
        {
            object? operand = input switch { "number" => 7, "null" => null, "expression" => new SqlExpression("score"), "date" => "2020-01-01 19:30:00", _ => new SqlExpression("'2020-01-01 19:30:00'") };
            if (model) Assert.Same(models, ApplyValue(models, or, not, operand, lower, upper)); else Assert.Same(query, ApplyValue(query, or, not, operand, lower, upper));
        }
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value is DBNull ? null : p.Value); var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        var ids = model ? models.OrderBy("id").Get().Select(p => Convert.ToInt64(p["id"])) : query.OrderBy("id").Get(db).Select(p => Convert.ToInt64(p["id"]));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(v => v.GetInt64()), ids);
    }
    [Fact]
    public void SourcesSnapshotAndInvalidBoundsDoNotImportBindings()
    {
        using var db = Database(); var source = new SqliteQueryBuilder().SelectRaw("?", 7);
        var query = new SqliteQueryBuilder("ranges").WhereBetweenColumns(source, "min_value", "max_value"); var clone = query.Clone(); source.SelectRaw("99");
        Assert.Equal(2L, Assert.Single(query.Get(db))["id"]); Assert.Equal(2L, Assert.Single(clone.Get(db))["id"]);
        var sql = query.ToSql(); var other = new SqliteQueryBuilder().SelectRaw("?", 99);
        Assert.Throws<ArgumentException>(() => query.WhereBetweenColumns(other, new SqlExpression("1"), new object()));
        Assert.Throws<ArgumentException>(() => query.WhereValueBetween(99, new SqlExpression("1"), new object()));
        Assert.Equal(sql, query.ToSql()); using var command = query.CreateCommand(db); Assert.Single(command.Parameters.Cast<DbParameter>());
    }
    [Fact]
    public void ModelValueOverloadsAndNamedCallbacksRemainFluent()
    {
        using var db = Database(); var calls = 0;
        var query = Model.Query<Range>(db).WhereBetweenColumnsSubquery(q => { calls++; q.SelectRaw("?", 7); }, "min_value", "max_value");
        Assert.Single(query.Get()); Assert.Single(query.ToBase().Get(db)); Assert.Equal(1, calls);
        Assert.Single(Model.Query<Range>(db).WhereValueBetween(7, "min_value", "max_value").Get());
        Assert.Single(Model.Query<Range>(db).Where("id", -1).OrWhereValueBetween(7, "min_value", "max_value").Get());
        Assert.Equal(2, Model.Query<Range>(db).WhereValueNotBetween(7, "min_value", "max_value").Get().Count);
        Assert.Equal(2, Model.Query<Range>(db).Where("id", -1).OrWhereValueNotBetween(7, "min_value", "max_value").Get().Count);
        Assert.Equal(2, Model.Query<Range>(db).WhereBetweenColumns("score", "min_value", "max_value").Get().Count);
    }
}
