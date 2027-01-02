using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class MixedColumnPredicateTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class MutableExpression(string sql) : ISqlExpression { public string Sql { get; set; } = sql; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mixed-column-predicates.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key,score integer,bonus integer); insert into users values (1,1,2),(2,2,2),(3,3,1),(4,null,2),(5,4,null)";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedMultiColumnCases(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users");
        var or = row.GetProperty("or").GetBoolean(); query.Where("id", or ? "=" : ">", or ? 1 : 0);
        object? value = row.GetProperty("value").ValueKind == JsonValueKind.Null ? null : row.GetProperty("value").GetInt32();
        object[] columns = row.GetProperty("shape").GetString() switch
        {
            "expressions" => [new SqlExpression("coalesce(score, 0)"), new MutableExpression("coalesce(bonus, 0)")],
            "mixed" => ["score", new SqlExpression("coalesce(bonus, 0)")],
            "callback" => [new SqlExpression("coalesce(score, 0)"), (Action<SqliteQueryBuilder>)(q => q.SelectRaw("coalesce(bonus, 0)"))],
            "condition" => ["score", new SqlConditionExpression("score is not null")],
            "empty" => [], _ => throw new InvalidOperationException()
        };
        var method = (or ? "OrWhere" : "Where") + row.GetProperty("mode").GetString();
        if (isModel)
        {
            var result = method switch
            {
                "Whereall" => model.WhereAll(columns, "=", value), "Whereany" => model.WhereAny(columns, "=", value), "Wherenone" => model.WhereNone(columns, "=", value),
                "OrWhereall" => model.OrWhereAll(columns, "=", value), "OrWhereany" => model.OrWhereAny(columns, "=", value), "OrWherenone" => model.OrWhereNone(columns, "=", value), _ => throw new InvalidOperationException()
            };
            Assert.Same(model, result);
        }
        else
        {
            var result = method switch
            {
                "Whereall" => query.WhereAll(columns, "=", value), "Whereany" => query.WhereAny(columns, "=", value), "Wherenone" => query.WhereNone(columns, "=", value),
                "OrWhereall" => query.OrWhereAll(columns, "=", value), "OrWhereany" => query.OrWhereAny(columns, "=", value), "OrWherenone" => query.OrWhereNone(columns, "=", value), _ => throw new InvalidOperationException()
            };
            Assert.Same(query, result);
        }
        Assert.Equal(row.GetProperty("sql").GetString(), query.ToRawSql());
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(id => id.GetInt64()), query.OrderBy("id").Get(db).Select(item => Convert.ToInt64(item["id"])));
    }
    [Fact]
    public void CapturesExpressionsEnumeratesOnceAndValidatesBeforeCallbacks()
    {
        var expression = new MutableExpression("score"); var enumerations = 0;
        IEnumerable<object> Columns() { enumerations++; yield return "bonus"; yield return expression; }
        var query = new SqliteQueryBuilder("users").WhereAny(Columns(), 2); expression.Sql = "0";
        Assert.Equal(1, enumerations); Assert.Contains("score = 2", query.ToRawSql());
        var before = query.ToRawSql(); var calls = 0;
        Assert.Throws<ArgumentException>(() => query.WhereAll(new object[] { (Action<SqliteQueryBuilder>)(_ => calls++), new object() }, 2));
        Assert.Equal(0, calls); Assert.Equal(before, query.ToRawSql());
        Assert.Throws<ArgumentException>(() => query.WhereAny(new object[] { "bonus", null! }, 2));
        Assert.Equal(before, query.ToRawSql());
    }
    [Fact]
    public void RetainsStringAndNestedCallbackOverloadsAndComparisonShorthands()
    {
        using var db = Database(); var model = new ModelQuery<User>(db);
        Assert.Same(model, model.WhereAll(new object[] { new SqlExpression("score") }, 2));
        Assert.Single(model.Get());
        Assert.Contains("(\"score\" = 2 and \"bonus\" = 2)", new SqliteQueryBuilder("users").WhereAll(new[] { "score", "bonus" }, 2).ToRawSql());
        Assert.Contains("((\"score\" = 2) or (\"bonus\" = 2))", new SqliteQueryBuilder("users").WhereAny(new Action<SqliteQueryBuilder>[] { q => q.Where("score", 2), q => q.Where("bonus", 2) }).ToRawSql());
        var query = new SqliteQueryBuilder("users"); object[] columns = [new SqlExpression("score")];
        query.WhereAll(columns, 2).WhereAny(columns, 2).WhereNone(columns, 2).OrWhereAll(columns, 2).OrWhereAny(columns, 2).OrWhereNone(columns, 2);
        using var command = query.CreateCommand(db);
        Assert.Equal(6, command.Parameters.Count);
    }
}
