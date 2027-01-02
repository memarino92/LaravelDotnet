using System.Data.Common;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class ExpressionCalendarTests
{
    private sealed class Event : Model { public override string Table => "events"; public override bool Timestamps => false; }
    private sealed class MutableExpression(string sql) : ISqlExpression { public string Sql { get; set; } = sql; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "expression-calendar.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table events (id integer primary key,created_at text); insert into events values (1,'2015-12-21 22:00:00'),(2,'2014-05-01 09:30:00'),(3,null),(4,'2016-01-02 00:00:00')";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedCalendarExpressionCases(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<Event>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("events"); var or = row.GetProperty("or").GetBoolean(); query.Where("id", ">", or ? 2 : 0);
        ISqlExpression column = new MutableExpression(row.GetProperty("column").GetString()!); var family = row.GetProperty("family").GetString()!;
        object scalar = family switch { "Date" => "2015-12-21", "Time" => "22:00:00", "Day" => 21, "Month" => 12, "Year" => 2015, _ => throw new InvalidOperationException() };
        object value = row.GetProperty("valueKind").GetString() switch
        {
            "scalar" => scalar, "datetime" => new DateTime(2015, 12, 21, 22, 0, 0),
            "expression" => new MutableExpression(scalar is string text ? "'" + text + "'" : Convert.ToString(scalar, System.Globalization.CultureInfo.InvariantCulture)!), _ => throw new InvalidOperationException()
        };
        dynamic target = isModel ? (object)model : query; var comparison = row.GetProperty("comparison").GetString()!;
        var method = (or ? "OrWhere" : "Where") + family;
        object result = (method, comparison == "shorthand") switch
        {
            ("WhereDate", false) => target.WhereDate(column, comparison, value), ("WhereDate", true) => target.WhereDate(column, value),
            ("OrWhereDate", false) => target.OrWhereDate(column, comparison, value), ("OrWhereDate", true) => target.OrWhereDate(column, value),
            ("WhereTime", false) => target.WhereTime(column, comparison, value), ("WhereTime", true) => target.WhereTime(column, value),
            ("OrWhereTime", false) => target.OrWhereTime(column, comparison, value), ("OrWhereTime", true) => target.OrWhereTime(column, value),
            ("WhereDay", false) => target.WhereDay(column, comparison, value), ("WhereDay", true) => target.WhereDay(column, value),
            ("OrWhereDay", false) => target.OrWhereDay(column, comparison, value), ("OrWhereDay", true) => target.OrWhereDay(column, value),
            ("WhereMonth", false) => target.WhereMonth(column, comparison, value), ("WhereMonth", true) => target.WhereMonth(column, value),
            ("OrWhereMonth", false) => target.OrWhereMonth(column, comparison, value), ("OrWhereMonth", true) => target.OrWhereMonth(column, value),
            ("WhereYear", false) => target.WhereYear(column, comparison, value), ("WhereYear", true) => target.WhereYear(column, value),
            ("OrWhereYear", false) => target.OrWhereYear(column, comparison, value), ("OrWhereYear", true) => target.OrWhereYear(column, value), _ => throw new InvalidOperationException()
        };
        Assert.Same(isModel ? (object)model : query, result);
        Assert.Equal(row.GetProperty("sql").GetString(), query.ToRawSql());
        using var command = query.CreateCommand(db);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(command.Parameters.Cast<DbParameter>().Select(p => p.Value is DBNull ? null : p.Value)));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(id => id.GetInt64()), query.OrderBy("id").Get(db).Select(item => Convert.ToInt64(item["id"])));
    }
    [Fact]
    public void CapturesColumnsAndRetainsDateOnlyTimeOnlyAndOffsetNormalization()
    {
        using var db = Database(); var expression = new MutableExpression("created_at");
        var query = new SqliteQueryBuilder("events").WhereDate(expression, new DateOnly(2015, 12, 21)).WhereTime(expression, new TimeOnly(22, 0)); expression.Sql = "null";
        Assert.Single(query.Get(db)); Assert.DoesNotContain("strftime('%Y-%m-%d', null)", query.ToRawSql());
        var model = new ModelQuery<Event>(db).WhereYear(new MutableExpression("created_at"), new DateTimeOffset(2015, 12, 21, 22, 0, 0, TimeSpan.FromHours(5.5)));
        Assert.Single(model.Get());
        var before = query.ToRawSql();
        Assert.Throws<ArgumentException>(() => query.WhereDay(new MutableExpression(""), 21));
        Assert.Throws<ArgumentNullException>(() => query.WhereMonth((ISqlExpression)null!, 12));
        Assert.Throws<ArgumentException>(() => query.WhereYear(new MutableExpression("created_at"), "invalid", 2015));
        Assert.Equal(before, query.ToRawSql());
    }
}
