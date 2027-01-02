using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class RowValueExpressionTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class MutableExpression(string sql) : ISqlExpression { public string Sql { get; set; } = sql; }
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "row-value-expressions.json")));
    public static IEnumerable<object[]> Cases()
    {
        using var doc = Fixture();
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key,score integer,bonus integer); insert into users values (1,1,2),(2,2,2),(3,3,1),(4,null,2),(5,4,null)";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedRowTupleCases(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users");
        var or = row.GetProperty("or").GetBoolean(); query.Where("id", or ? "=" : ">", or ? 1 : 0);
        object[] columns = row.GetProperty("shape").GetString() switch
        {
            "mixed" => ["score", new MutableExpression("coalesce(bonus, 0)")],
            "expressions" => [new SqlExpression("coalesce(score, 0)"), new MutableExpression("coalesce(bonus, 0)")],
            "condition" => [new SqlConditionExpression("score is not null"), "bonus"], _ => throw new InvalidOperationException()
        };
        object?[] values = row.GetProperty("rhs").GetString() switch
        {
            "bound" => [2, 2], "expression" => [2, new MutableExpression("1 + 1")], "null" => [null, 2], _ => throw new InvalidOperationException()
        };
        var comparison = row.GetProperty("comparison").GetString()!;
        if (isModel) Assert.Same(model, or ? model.OrWhereRowValues(columns, comparison, values) : model.WhereRowValues(columns, comparison, values));
        else Assert.Same(query, or ? query.OrWhereRowValues(columns, comparison, values) : query.WhereRowValues(columns, comparison, values));
        Assert.Equal(row.GetProperty("sql").GetString(), query.ToRawSql());
        using var command = query.CreateCommand(db);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(command.Parameters.Cast<System.Data.Common.DbParameter>().Select(p => p.Value is DBNull ? null : p.Value)));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(id => id.GetInt64()), query.OrderBy("id").Get(db).Select(item => Convert.ToInt64(item["id"])));
    }
    [Fact]
    public void MatchesNativeValidationAndLeavesQueryUnchanged()
    {
        using var doc = Fixture();
        foreach (var row in doc.RootElement.GetProperty("errors").EnumerateArray())
        {
            var query = new SqliteQueryBuilder("users").Where("id", 1);
            Assert.Throws<ArgumentException>(() => query.WhereRowValues(new object[] { "score", new SqlExpression("bonus") }, row.GetProperty("type").GetString() == "operator" ? "< (1, 2) or 1=1 or (1, 2) <" : "<", row.GetProperty("type").GetString() == "arity" ? new object?[] { 1 } : [1, 2]));
            Assert.Equal(row.GetProperty("sql").GetString(), query.ToRawSql());
        }
    }
    [Fact]
    public void SnapshotsColumnsAndValuesAndRejectsInvalidListsBeforeBinding()
    {
        var column = new MutableExpression("score"); var value = new MutableExpression("2"); var columnsRead = 0; var valuesRead = 0;
        IEnumerable<object> Columns() { columnsRead++; yield return column; yield return "bonus"; }
        IEnumerable<object?> Values() { valuesRead++; yield return value; yield return 2; }
        var query = new SqliteQueryBuilder("users").WhereRowValues(Columns(), "=", Values()); column.Sql = "0"; value.Sql = "0";
        Assert.Equal(1, columnsRead); Assert.Equal(1, valuesRead);
        Assert.Equal("select * from \"users\" where (score, \"bonus\") = (2, 2)", query.ToRawSql());
        var before = query.ToRawSql();
        Assert.Throws<ArgumentException>(() => query.WhereRowValues(new object[] { "score", new object() }, "=", [2, 2]));
        Assert.Throws<ArgumentException>(() => query.WhereRowValues(new object[] { "score", "bonus" }, "=", [2, new MutableExpression("")]));
        Assert.Throws<ArgumentException>(() => query.WhereRowValues(Array.Empty<object>(), "=", []));
        Assert.Equal(before, query.ToRawSql());
        using var db = Database(); using var command = query.CreateCommand(db); Assert.Single(command.Parameters);
        Assert.Equal("select * from \"users\" where (\"score\", \"bonus\") = (2, 2)", new SqliteQueryBuilder("users").WhereRowValues(new[] { "score", "bonus" }, "=", new object?[] { 2, 2 }).ToRawSql());
    }
}
