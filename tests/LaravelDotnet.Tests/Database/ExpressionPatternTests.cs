using System.Data.Common;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class ExpressionPatternTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class MutableExpression(string sql) : ISqlExpression { public string Sql { get; set; } = sql; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "expression-patterns.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key,name text); insert into users values (1,'Alpha'),(2,'alpha'),(3,'beta'),(4,'Hell* world?end'),(5,null),(6,'caf\u00e9'),(7,'[a]'),(8,'?star*')";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedSqliteExpressionPatterns(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users"); var or = row.GetProperty("or").GetBoolean(); query.Where("id", or ? "=" : ">", or ? 1 : 0);
        var text = row.GetProperty("column").GetString()!;
        ISqlExpression column = text == "name is not null" ? new SqlConditionExpression(text) : new MutableExpression(text);
        var pattern = row.GetProperty("pattern").GetString()!; var sensitive = row.GetProperty("sensitive").GetBoolean(); var not = row.GetProperty("not").GetBoolean();
        if (isModel)
        {
            Assert.Same(model, (or, not) switch
            {
                (false, false) => model.WhereLike(column, pattern, sensitive), (false, true) => model.WhereNotLike(column, pattern, sensitive),
                (true, false) => model.OrWhereLike(column, pattern, sensitive), (true, true) => model.OrWhereNotLike(column, pattern, sensitive)
            });
        }
        else
        {
            Assert.Same(query, (or, not) switch
            {
                (false, false) => query.WhereLike(column, pattern, sensitive), (false, true) => query.WhereNotLike(column, pattern, sensitive),
                (true, false) => query.OrWhereLike(column, pattern, sensitive), (true, true) => query.OrWhereNotLike(column, pattern, sensitive)
            });
        }
        Assert.Equal(row.GetProperty("sql").GetString(), query.ToRawSql());
        using var command = query.CreateCommand(db);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(command.Parameters.Cast<DbParameter>().Select(p => p.Value is DBNull ? null : p.Value)));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(id => id.GetInt64()), query.OrderBy("id").Get(db).Select(item => Convert.ToInt64(item["id"])));
    }
    [Fact]
    public void CapturesExpressionAndRejectsInvalidArgumentsWithoutBinding()
    {
        var expression = new MutableExpression("lower(name)"); var query = new SqliteQueryBuilder("users").WhereLike(expression, "a%"); expression.Sql = "name";
        Assert.Equal("select * from \"users\" where lower(name) like 'a%'", query.ToRawSql());
        var before = query.ToRawSql();
        Assert.Throws<ArgumentException>(() => query.OrWhereLike(new MutableExpression(""), "%"));
        Assert.Throws<ArgumentNullException>(() => query.WhereNotLike((ISqlExpression)null!, "%"));
        Assert.Throws<ArgumentNullException>(() => query.WhereLike(new SqlExpression("name"), null!));
        Assert.Equal(before, query.ToRawSql());
        using var db = Database(); using var command = query.CreateCommand(db); Assert.Single(command.Parameters);
        var model = new ModelQuery<User>(db).WhereLike(new SqlExpression("name"), "a%").OrWhereNotLike(new SqlExpression("name"), "z%"); Assert.Equal(7, model.Get().Count);
        Assert.Equal("select * from \"users\" where \"name\" glob 'Hell[*] ?orld[?]*'", new SqliteQueryBuilder("users").WhereLike("name", "Hell* _orld?%", true).ToRawSql());
    }
}
