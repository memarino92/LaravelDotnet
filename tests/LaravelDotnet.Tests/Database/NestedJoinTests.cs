using System.Data.Common;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class NestedJoinTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "nested-joins.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key); insert into users values (1),(2),(3),(4); create table profiles (id integer primary key,user_id integer,type_id integer,country_id integer,enabled integer); insert into profiles values (1,1,1,1,1),(2,2,2,2,1),(3,3,3,3,0),(4,4,4,9,1); create table types (id integer primary key,category_id integer); insert into types values (1,1),(2,2),(3,2),(4,3); create table countries (id integer primary key,planet_id integer); insert into countries values (1,1),(2,2),(3,3); create table planets (id integer primary key,settled integer,population integer); insert into planets values (1,1,10000),(2,0,20000),(3,1,30000)";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedNestedJoinedTables(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users"); var shape = row.GetProperty("shape").GetString(); var inner = row.GetProperty("inner").GetString()!;
        Action<SqliteJoinClause> configure = join =>
        {
            join.On("users.id", "profiles.user_id"); if (row.GetProperty("bindingOrder").GetString() == "before") join.Where("profiles.enabled", 1);
            if (shape == "simple")
            {
                _ = inner switch { "inner" => join.Join("types", "profiles.type_id", "=", "types.id"), "left" => join.LeftJoin("types", "profiles.type_id", "=", "types.id"), "right" => join.RightJoin("types", "profiles.type_id", "=", "types.id"), "cross" => join.CrossJoin("types", "profiles.type_id", "=", "types.id"), _ => throw new InvalidOperationException() };
            }
            else
            {
                Action<SqliteJoinClause> types = child => child.On("profiles.type_id", "types.id").Where("types.category_id", ">=", 2);
                _ = inner switch { "inner" => join.Join("types", types), "left" => join.LeftJoin("types", types), "right" => join.RightJoin("types", types), "cross" => join.CrossJoin("types", types), _ => throw new InvalidOperationException() };
                join.LeftJoin("countries", country => country.On("profiles.country_id", "countries.id").Join("planets", planet => planet.On("countries.planet_id", "planets.id").Where("planets.settled", 1).Where("planets.population", ">=", 10000)));
            }
            if (row.GetProperty("bindingOrder").GetString() == "after") join.Where("profiles.enabled", 1);
            if (shape == "advanced") join.WhereExists(q => q.From("countries").SelectRaw("1").Join("planets", planet => planet.On("countries.planet_id", "planets.id").Where("planets.settled", 1)).WhereColumn("countries.id", "profiles.country_id").Where("planets.population", ">=", 10000));
        };
        var left = row.GetProperty("outer").GetString() == "left";
        if (row.GetProperty("source").GetString() == "subquery")
        {
            var source = new SqliteQueryBuilder("profiles").Where("profiles.id", ">", 0);
            if (isModel) Assert.Same(model, left ? model.LeftJoinSub(source, "profiles", configure) : model.JoinSub(source, "profiles", configure));
            else Assert.Same(query, left ? query.LeftJoinSub(source, "profiles", configure) : query.JoinSub(source, "profiles", configure));
        }
        else if (isModel) Assert.Same(model, left ? model.LeftJoin("profiles", configure) : model.Join("profiles", configure));
        else Assert.Same(query, left ? query.LeftJoin("profiles", configure) : query.Join("profiles", configure));
        query.Select("users.id as user_id", "profiles.id as profile_id", "types.id as type_id");
        if (shape != "simple") query.AddSelect("countries.id as country_id", "planets.id as planet_id");
        query.Where("users.id", ">", 0);
        Assert.Equal(row.GetProperty("sql").GetString(), query.ToRawSql());
        using var command = query.CreateCommand(db);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(command.Parameters.Cast<DbParameter>().Select(p => p.Value is DBNull ? null : p.Value)));
        Assert.Equal(command.Parameters.Count, command.Parameters.Cast<DbParameter>().Select(p => p.ParameterName).Distinct().Count());
        query.OrderBy("user_id").OrderBy("profile_id").OrderBy("type_id"); if (shape != "simple") query.OrderBy("country_id").OrderBy("planet_id");
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("rows")), JsonSerializer.Serialize(query.Get(db)));
    }
    [Fact]
    public void SupportsShorthandsValueJoinsCrossTablesAndRejectedChildIsolation()
    {
        using var db = Database(); SqliteJoinClause? clause = null;
        var query = new SqliteQueryBuilder("users").Join("profiles", join =>
        {
            clause = join; join.On("users.id", "profiles.user_id").Where("profiles.enabled", 1)
                .Join("types", new SqlExpression("profiles.type_id"), "types.id")
                .LeftJoin("countries", "profiles.country_id", "countries.id").RightJoin("planets", "countries.planet_id", "planets.id");
        });
        Assert.Contains("inner join (\"profiles\" inner join \"types\"", query.ToSql()); Assert.NotEmpty(query.Get(db));
        Assert.NotNull(clause); var before = clause.CompileTable("\"profiles\""); var count = clause.Bindings.Count();
        Assert.Throws<ArgumentException>(() => clause.Join("", "a", "b"));
        Assert.Throws<ArgumentNullException>(() => clause.LeftJoin("types", (Action<SqliteJoinClause>)null!));
        Assert.Throws<ArgumentException>(() => clause.Join("types", child => child.Where("types.id", "invalid", 2)));
        Assert.Equal(before, clause.CompileTable("\"profiles\"")); Assert.Equal(count, clause.Bindings.Count());
        var valueJoins = new SqliteQueryBuilder("users").Join("profiles", join => join.On("users.id", "profiles.user_id").JoinWhere("types", "types.category_id", ">=", 2).LeftJoinWhere("countries", "countries.id", ">", 0).RightJoinWhere("planets", "planets.settled", "=", 1).CrossJoin("users as others"));
        using var command = valueJoins.CreateCommand(db); Assert.Equal(3, command.Parameters.Count);
        Assert.Contains("cross join \"users\" as \"others\"", command.CommandText);
        var cross = new SqliteQueryBuilder("users").Join("profiles", join => join.On("users.id", "profiles.user_id").CrossJoin("types", "profiles.type_id", "types.id"));
        Assert.Equal(4, cross.Get(db).Count);
    }
}
