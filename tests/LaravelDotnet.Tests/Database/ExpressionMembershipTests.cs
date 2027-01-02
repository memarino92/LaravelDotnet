using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class ExpressionMembershipTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class MutableExpression(string sql) : ISqlExpression { public string Sql { get; set; } = sql; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "expression-membership.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key,score integer); insert into users values (1,1),(2,2),(3,3),(4,null),(5,4)";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesNativeMembershipCases(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users");
        var or = row.GetProperty("or").GetBoolean(); var not = row.GetProperty("not").GetBoolean(); query.Where("id", or ? "=" : ">", or ? 1 : 0);
        ISqlExpression column = row.GetProperty("column").GetString() == "score is not null" ? new SqlConditionExpression("score is not null") : new MutableExpression("coalesce(score, 0)");
        var shape = row.GetProperty("shape").GetString()!;
        var method = (or ? "OrWhere" : "Where") + (shape.StartsWith("integer", StringComparison.Ordinal) ? "Integer" : "") + (not ? "NotIn" : "In") + (shape.StartsWith("integer", StringComparison.Ordinal) ? "Raw" : "");
        // Dynamic dispatch exercises the public overload selected by each native source shape.
        dynamic target = isModel ? (object)model : query;
        dynamic values = shape switch
        {
            "list" => new object?[] { 1, 3 }, "expressions" => new object?[] { 1, new MutableExpression("1 + 2") },
            "empty" or "integer-empty" => Array.Empty<object?>(), "null" => new object?[] { null, 2 }, "integer" => new object?[] { "1", "3" },
            "subquery" => new SqliteQueryBuilder("users").Select("score").Where("id", "<=", 3),
            "callback" => (Action<SqliteQueryBuilder>)(q => q.From("users").Select("score").Where("id", "<=", 3)),
            "model-source" => isModel ? (object)new ModelQuery<User>(db).Select("score").Where("id", "<=", 3) : new ModelQuery<User>(db).Select("score").Where("id", "<=", 3).ToBase(),
            _ => throw new InvalidOperationException()
        };
        object result = method switch
        {
            "WhereIn" => target.WhereIn(column, values), "WhereNotIn" => target.WhereNotIn(column, values), "OrWhereIn" => target.OrWhereIn(column, values), "OrWhereNotIn" => target.OrWhereNotIn(column, values),
            "WhereIntegerInRaw" => target.WhereIntegerInRaw(column, values), "WhereIntegerNotInRaw" => target.WhereIntegerNotInRaw(column, values), "OrWhereIntegerInRaw" => target.OrWhereIntegerInRaw(column, values), "OrWhereIntegerNotInRaw" => target.OrWhereIntegerNotInRaw(column, values), _ => throw new InvalidOperationException()
        };
        Assert.Same(isModel ? (object)model : query, result);
        Assert.Equal(row.GetProperty("sql").GetString(), query.ToRawSql());
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(id => id.GetInt64()), query.OrderBy("id").Get(db).Select(item => Convert.ToInt64(item["id"])));
    }
    [Fact]
    public void CapturesColumnsAndValuesAndRejectsBeforeChangingBindings()
    {
        var column = new MutableExpression("score"); var value = new MutableExpression("3"); var reads = 0;
        IEnumerable<object?> Values() { reads++; yield return 1; yield return value; }
        var query = new SqliteQueryBuilder("users").WhereIn(column, Values()); column.Sql = "0"; value.Sql = "0";
        Assert.Equal(1, reads); Assert.Equal("select * from \"users\" where score in (1, 3)", query.ToRawSql());
        var before = query.ToRawSql(); var calls = 0;
        Assert.Throws<ArgumentException>(() => query.WhereIn(new MutableExpression(""), q => { calls++; q.SelectRaw("1"); })); Assert.Equal(0, calls);
        Assert.Throws<ArgumentException>(() => query.WhereIn(new SqlExpression("score"), new object?[] { 1, new MutableExpression("") }));
        Assert.Throws<ArgumentException>(() => query.WhereIn(new SqlExpression("score"), new object[] { new[] { 1 } }));
        Assert.Throws<ArgumentException>(() => query.WhereIntegerInRaw(new SqlExpression("score"), new[] { new object() }));
        Assert.Equal(before, query.ToRawSql());
        using var db = Database(); using var command = query.CreateCommand(db); Assert.Single(command.Parameters);
        Assert.Equal("select * from \"users\" where 0 = 1", new SqliteQueryBuilder("users").WhereIn(new SqlExpression("score"), Array.Empty<int>()).ToRawSql());
    }
}
