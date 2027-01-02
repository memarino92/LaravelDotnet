using System.Data.Common;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class JoinExpressionTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class MutableExpression(string sql) : ISqlExpression { public string Sql { get; set; } = sql; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "join-expressions.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key,score integer); insert into users values (1,1),(2,2),(3,null); create table profiles (id integer primary key,user_id integer,score integer); insert into profiles values (1,1,2),(2,1,3),(3,2,null),(4,9,4)";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedJoinExpressions(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users"); var or = row.GetProperty("or").GetBoolean(); var comparison = row.GetProperty("comparison").GetString()!;
        Action<SqliteJoinClause> configure = join =>
        {
            join.On("users.id", "=", "profiles.user_id");
            switch (row.GetProperty("shape").GetString())
            {
                case "on-left": if (or) join.OrOn(new MutableExpression("coalesce(users.score, 0) + 1"), comparison, "profiles.score"); else join.On(new MutableExpression("coalesce(users.score, 0) + 1"), comparison, "profiles.score"); break;
                case "on-right": if (or) join.OrOn("users.score", comparison, new MutableExpression("coalesce(profiles.score, 0) - 1")); else join.On("users.score", comparison, new MutableExpression("coalesce(profiles.score, 0) - 1")); break;
                case "on-both": if (or) join.OrOn(new MutableExpression("coalesce(users.score, 0) + 1"), comparison, new MutableExpression("coalesce(profiles.score, 0)")); else join.On(new MutableExpression("coalesce(users.score, 0) + 1"), comparison, new MutableExpression("coalesce(profiles.score, 0)")); break;
                case "where": if (or) join.OrWhere(new MutableExpression("coalesce(profiles.score, 0)"), comparison, 2); else join.Where(new MutableExpression("coalesce(profiles.score, 0)"), comparison, 2); break;
                case "rhs-expression": if (or) join.OrWhere("profiles.score", comparison, new MutableExpression("users.score + 1")); else join.Where("profiles.score", comparison, new MutableExpression("users.score + 1")); break;
                case "condition": if (or) join.OrWhere(new SqlConditionExpression("profiles.score is not null")); else join.Where(new SqlConditionExpression("profiles.score is not null")); break;
                case "null": if (or) join.OrWhereNull(new MutableExpression("nullif(profiles.score, 2)")); else join.WhereNull(new MutableExpression("nullif(profiles.score, 2)")); break;
                case "not-null": if (or) join.OrWhereNotNull(new MutableExpression("nullif(profiles.score, 2)")); else join.WhereNotNull(new MutableExpression("nullif(profiles.score, 2)")); break;
                case "membership": if (or) join.OrWhereIn(new MutableExpression("coalesce(profiles.score, 0)"), new object[] { 0, new MutableExpression("3") }); else join.WhereIn(new MutableExpression("coalesce(profiles.score, 0)"), new object[] { 0, new MutableExpression("3") }); break;
                case "not-membership": if (or) join.OrWhereNotIn(new MutableExpression("coalesce(profiles.score, 0)"), new object[] { 0, new MutableExpression("3") }); else join.WhereNotIn(new MutableExpression("coalesce(profiles.score, 0)"), new object[] { 0, new MutableExpression("3") }); break;
                case "nested":
                    Action<SqliteJoinClause> nested = child => child.On(new MutableExpression("coalesce(users.score, 0) + 1"), comparison, "profiles.score").OrWhere(new MutableExpression("coalesce(profiles.score, 0)"), 2);
                    if (or) join.OrWhere(nested); else join.Where(nested); break;
            }
        };
        if (isModel) Assert.Same(model, row.GetProperty("join").GetString() == "left" ? model.LeftJoin("profiles", configure) : model.Join("profiles", configure));
        else Assert.Same(query, row.GetProperty("join").GetString() == "left" ? query.LeftJoin("profiles", configure) : query.Join("profiles", configure));
        query.Where("users.id", ">", 0).Select("users.id as user_id", "profiles.id as profile_id");
        Assert.Equal(row.GetProperty("sql").GetString(), query.ToRawSql());
        using var command = query.CreateCommand(db);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(command.Parameters.Cast<DbParameter>().Select(p => p.Value is DBNull ? null : p.Value)));
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("rows")), JsonSerializer.Serialize(query.OrderBy("user_id").OrderBy("profile_id").Get(db)));
    }
    [Fact]
    public void CapturesContractsAndPreservesClauseStateAfterValidationErrors()
    {
        var column = new MutableExpression("users.id"); var value = new MutableExpression("users.score + 1"); SqliteJoinClause? clause = null;
        var query = new SqliteQueryBuilder("users").Join("profiles", join => { clause = join; join.On(column, "profiles.user_id").Where("profiles.score", value); }); column.Sql = "0"; value.Sql = "0";
        Assert.Equal("select * from \"users\" inner join \"profiles\" on users.id = \"profiles\".\"user_id\" and \"profiles\".\"score\" = users.score + 1", query.ToRawSql());
        Assert.NotNull(clause); var before = clause.Compile();
        Assert.Throws<ArgumentException>(() => clause.On(new MutableExpression(""), "profiles.id"));
        Assert.Throws<ArgumentException>(() => clause.Where(new MutableExpression("profiles.score"), "invalid", 2));
        Assert.Throws<ArgumentException>(() => clause.WhereIn(new MutableExpression("profiles.score"), new object[] { 2, new MutableExpression("") }));
        Assert.Equal(before, clause.Compile()); Assert.Empty(clause.Bindings);
        clause.OrOn(new SqlExpression("1"), new SqlExpression("1")).Where(new SqlConditionExpression("1 = 1"), "invalid", new object()).OrWhere(new SqlConditionExpression("1 = 1"), "invalid", new object());
        Assert.Empty(clause.Bindings);
        using var db = Database(); Assert.Single(query.Get(db));
    }
}
