using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class NegatedExpressionTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class CustomExpression(string sql) : ISqlExpression { public string Sql => sql; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "negated-expressions.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key,score integer); insert into users values (1,1),(2,2),(3,3),(4,null),(5,4)";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedNegatedExpressionCases(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users"); var or = row.GetProperty("or").GetBoolean(); query.Where("id", or ? "=" : ">", or ? 1 : 0);
        Action<SqliteQueryBuilder> configure = q => q.From("users as lookup").Select("lookup.score").WhereColumn("lookup.id", "users.id").Where("lookup.id", ">", 0);
        var source = new SqliteQueryBuilder(); configure(source); var modelSource = new ModelQuery<User>(db); configure(modelSource.QueryBuilder);
        dynamic column = row.GetProperty("shape").GetString() switch
        {
            "expression" => new CustomExpression("coalesce(score, 0)"), "condition" => new SqlConditionExpression("score is not null"), "subquery" => (object)source, "callback" => configure,
            "model-source" => isModel ? (object)modelSource : modelSource.ToBase(), _ => throw new InvalidOperationException()
        };
        object? value = row.GetProperty("rhs").GetString() switch { "bound" => 2, "expression" => new CustomExpression("2"), "null" => null, _ => throw new InvalidOperationException() };
        dynamic target = isModel ? (object)model : query;
        object result = or ? target.OrWhereNot(column, row.GetProperty("comparison").GetString()!, value) : target.WhereNot(column, row.GetProperty("comparison").GetString()!, value);
        Assert.Same(isModel ? (object)model : query, result);
        Assert.Equal(row.GetProperty("sql").GetString(), query.ToRawSql());
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(id => id.GetInt64()), query.OrderBy("id").Get(db).Select(item => Convert.ToInt64(item["id"])));
    }
    [Fact]
    public void KeepsConditionDispatchShorthandsAndNestedNegation()
    {
        using var db = Database(); var model = new ModelQuery<User>(db);
        Assert.Same(model, model.WhereNot(new SqlConditionExpression("score is null")));
        Assert.Equal(4, model.Get().Count);
        Assert.Equal("select * from \"users\" where not score is null", new SqliteQueryBuilder("users").WhereNot(new SqlConditionExpression("score is null"), "invalid", new object()).ToRawSql());
        Assert.Equal("select * from \"users\" where not (\"score\" = 2)", new SqliteQueryBuilder("users").WhereNot(q => q.Where("score", 2)).ToRawSql());
        Assert.Equal("select * from \"users\" where not \"score\" = 2", new SqliteQueryBuilder("users").WhereNot("score", 2).ToRawSql());
        var query = new SqliteQueryBuilder("users").WhereNot(new CustomExpression("score"), 2).OrWhereNot(new CustomExpression("score"), 3)
            .WhereNot(new SqliteQueryBuilder().SelectRaw("1"), 2).OrWhereNot(new SqliteQueryBuilder().SelectRaw("1"), 3)
            .WhereNot(q => q.SelectRaw("1"), 2).OrWhereNot(q => q.SelectRaw("1"), 3).OrWhereNot(new SqlConditionExpression("score is null"));
        using var command = query.CreateCommand(db); Assert.Equal(6, command.Parameters.Count);
        Assert.Same(model, model.OrWhereNot(new SqlConditionExpression("score is null")));
        Assert.Same(model, model.WhereNot(new ModelQuery<User>(db).Select("score").Where("id", 1), 2));
        Assert.Same(model, model.OrWhereNot(new ModelQuery<User>(db).Select("score").Where("id", 1), 3));
    }
    [Fact]
    public void InvalidExpressionDoesNotChangeQuery()
    {
        var query = new SqliteQueryBuilder("users").Where("id", 1); var before = query.ToRawSql();
        Assert.Throws<ArgumentException>(() => query.WhereNot(new CustomExpression(""), 2));
        Assert.Throws<ArgumentException>(() => query.WhereNot(new CustomExpression("score"), ">", null));
        Assert.Throws<ArgumentNullException>(() => query.OrWhereNot((ISqlConditionExpression)null!));
        Assert.Equal(before, query.ToRawSql());
    }
}
