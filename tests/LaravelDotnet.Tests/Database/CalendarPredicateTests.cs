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
public sealed class CalendarPredicateTests
{
    private class Event : Model { public override string Table => "events"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table events (id integer primary key, created_at text); insert into events values (1,'2015-12-21 22:00:00'),(2,'2014-05-01 09:30:00'),(3,null),(4,'2016-01-02 00:00:00')";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "calendar-predicates.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static object Value(string family, string kind)
    {
        object scalar = family switch { "Date" => "2015-12-21", "Time" => "22:00:00", "Day" => 21, "Month" => 12, _ => 2015 };
        return kind switch
        {
            "datetime" => new DateTime(2015, 12, 21, 22, 0, 0),
            "offset" => new DateTimeOffset(2015, 12, 21, 22, 0, 0, TimeSpan.FromMinutes(330)),
            "only" => family == "Time" ? (object)new TimeOnly(22, 0, 0) : new DateOnly(2015, 12, 21),
            "expression" => new SqlExpression(scalar is string text ? "'" + text + "'" : Convert.ToString(scalar, System.Globalization.CultureInfo.InvariantCulture)!),
            _ => scalar
        };
    }
    private static SqliteQueryBuilder Apply(SqliteQueryBuilder query, string family, bool or, string comparison, object value)
    {
        var shorthand = comparison == "shorthand";
        return (family, or) switch
        {
            ("Date", false) => shorthand ? query.WhereDate("created_at", value) : query.WhereDate("created_at", comparison, value),
            ("Date", true) => shorthand ? query.OrWhereDate("created_at", value) : query.OrWhereDate("created_at", comparison, value),
            ("Time", false) => shorthand ? query.WhereTime("created_at", value) : query.WhereTime("created_at", comparison, value),
            ("Time", true) => shorthand ? query.OrWhereTime("created_at", value) : query.OrWhereTime("created_at", comparison, value),
            ("Day", false) => shorthand ? query.WhereDay("created_at", value) : query.WhereDay("created_at", comparison, value),
            ("Day", true) => shorthand ? query.OrWhereDay("created_at", value) : query.OrWhereDay("created_at", comparison, value),
            ("Month", false) => shorthand ? query.WhereMonth("created_at", value) : query.WhereMonth("created_at", comparison, value),
            ("Month", true) => shorthand ? query.OrWhereMonth("created_at", value) : query.OrWhereMonth("created_at", comparison, value),
            ("Year", false) => shorthand ? query.WhereYear("created_at", value) : query.WhereYear("created_at", comparison, value),
            ("Year", true) => shorthand ? query.OrWhereYear("created_at", value) : query.OrWhereYear("created_at", comparison, value),
            _ => throw new ArgumentException("Unknown native calendar scenario.", nameof(family))
        };
    }
    private static ModelQuery<Event> Apply(ModelQuery<Event> query, string family, bool or, string comparison, object value)
    {
        var shorthand = comparison == "shorthand";
        return (family, or) switch
        {
            ("Date", false) => shorthand ? query.WhereDate("created_at", value) : query.WhereDate("created_at", comparison, value),
            ("Date", true) => shorthand ? query.OrWhereDate("created_at", value) : query.OrWhereDate("created_at", comparison, value),
            ("Time", false) => shorthand ? query.WhereTime("created_at", value) : query.WhereTime("created_at", comparison, value),
            ("Time", true) => shorthand ? query.OrWhereTime("created_at", value) : query.OrWhereTime("created_at", comparison, value),
            ("Day", false) => shorthand ? query.WhereDay("created_at", value) : query.WhereDay("created_at", comparison, value),
            ("Day", true) => shorthand ? query.OrWhereDay("created_at", value) : query.OrWhereDay("created_at", comparison, value),
            ("Month", false) => shorthand ? query.WhereMonth("created_at", value) : query.WhereMonth("created_at", comparison, value),
            ("Month", true) => shorthand ? query.OrWhereMonth("created_at", value) : query.OrWhereMonth("created_at", comparison, value),
            ("Year", false) => shorthand ? query.WhereYear("created_at", value) : query.WhereYear("created_at", comparison, value),
            ("Year", true) => shorthand ? query.OrWhereYear("created_at", value) : query.OrWhereYear("created_at", comparison, value),
            _ => throw new ArgumentException("Unknown native calendar scenario.", nameof(family))
        };
    }
    [Theory, MemberData(nameof(Cases))]
    public void CalendarSqlBindingsAndRowsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<Event>(db);
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("events");
        var or = row.GetProperty("or").GetBoolean(); query.Where("id", ">", or ? 2 : 0);
        var family = row.GetProperty("family").GetString()!; var comparison = row.GetProperty("comparison").GetString()!;
        var value = Value(family, row.GetProperty("valueKind").GetString()!);
        if (model) Assert.Same(models, Apply(models, family, or, comparison, value)); else Assert.Same(query, Apply(query, family, or, comparison, value));
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value); var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        var ids = model ? models.OrderBy("id").Get().Select(p => Convert.ToInt64(p["id"])) : query.OrderBy("id").Get(db).Select(p => Convert.ToInt64(p["id"]));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(v => v.GetInt64()), ids);
    }
}
