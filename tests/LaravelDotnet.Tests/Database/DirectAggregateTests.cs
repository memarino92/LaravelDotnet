using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class DirectAggregateTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class SoftUser : Model { public override string Table => "soft_users"; public override bool Timestamps => false; public override bool UsesSoftDeletes => true; }
    private sealed class CustomExpression(string sql) : ISqlExpression { public string Sql => sql; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "direct-aggregates.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key,score integer,bonus integer); insert into users values (1,1,2),(2,2,2),(3,3,1),(4,null,2),(5,4,null); create table soft_users (id integer primary key,score integer,deleted_at text); insert into soft_users values (1,2,null),(2,8,'2001-01-01')";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesNativeAggregates(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var inner = Database(); using var db = new CountingDbConnection(inner); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users"); query.Select("id", "score", "bonus").Where("id", ">", 0);
        var shape = row.GetProperty("shape").GetString();
        if (shape == "empty") query.Where("id", "<", 0);
        if (shape == "distinct") query.Distinct();
        if (shape is "grouped" or "having") query.GroupBy("bonus").OrderBy("bonus");
        if (shape == "having") query.Having("bonus", ">", 0);
        if (shape == "union") query.Where("id", "<=", 2).UnionAll(new SqliteQueryBuilder("users").Select("id", "score", "bonus").Where("id", ">", 2));
        var calls = 0; if (shape == "callback") query.BeforeQuery(q => { calls++; q.Where("score", ">=", 2); });
        dynamic column = row.GetProperty("operand").GetString() switch
        {
            "string" => (object)"score", "expression" => new CustomExpression("coalesce(score, 0) + 1"), "condition" => new SqlConditionExpression("score is not null"), _ => throw new InvalidOperationException()
        };
        string? sql = null; object?[]? bindings = null;
        db.BeforeExecute = command => { sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", "?"); bindings = command.Parameters.Cast<DbParameter>().Select(p => p.Value is DBNull ? null : p.Value).ToArray(); };
        object? result;
        if (isModel)
        {
            result = row.GetProperty("function").GetString() switch
            {
                "count" => model.Count(column), "sum" => model.Sum(column), "avg" => model.Avg(column), "average" => model.Average(column), "min" => model.Min(column), "max" => model.Max(column), _ => throw new InvalidOperationException()
            };
        }
        else
        {
            result = row.GetProperty("function").GetString() switch
            {
                "count" => query.Count(db, column), "sum" => query.Sum(db, column), "avg" => query.Avg(db, column), "average" => query.Average(db, column), "min" => query.Min(db, column), "max" => query.Max(db, column), _ => throw new InvalidOperationException()
            };
        }
        if (row.GetProperty("result").ValueKind == JsonValueKind.Null) Assert.Null(result);
        else Assert.Equal(row.GetProperty("result").GetDouble(), Convert.ToDouble(result, CultureInfo.InvariantCulture), 10);
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(bindings));
        Assert.Equal(row.GetProperty("calls").GetInt32(), calls); Assert.Equal(row.GetProperty("pending").GetInt32(), query.BeforeQueryCallbacks.Count);
    }
    [Fact]
    public void PreservesProjectionAndAppliesModelScopes()
    {
        using var db = Database(); var model = new ModelQuery<User>(db).Select("id", "score").Where("id", "<=", 3).OrderBy("id");
        var before = model.QueryBuilder.ToSql();
        Assert.Equal(3, model.Count("score")); Assert.Equal(6L, model.Sum("score")); Assert.Equal(2, model.Average("score"));
        Assert.Equal(1L, model.Min("score")); Assert.Equal(3L, model.Max("score"));
        Assert.Equal(before, model.QueryBuilder.ToSql()); Assert.Equal(3, model.Get().Count);
        var soft = new ModelQuery<SoftUser>(db); Assert.Equal(2L, soft.Sum(new CustomExpression("score")));
        Assert.Equal(10L, new ModelQuery<SoftUser>(db).WithTrashed().Sum("score"));
        var query = new SqliteQueryBuilder("users"); Assert.Throws<ArgumentException>(() => query.Sum(db, new CustomExpression("")));
        Assert.Throws<ArgumentNullException>(() => query.Count(db, (string)null!));
        Assert.Throws<ArgumentNullException>(() => query.Sum(db, (ISqlExpression)null!));
        Assert.Equal(5, query.Count(db));
    }
}
