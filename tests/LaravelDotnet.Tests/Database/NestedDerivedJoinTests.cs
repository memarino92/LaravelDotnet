using System.Data.Common;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class NestedDerivedJoinTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class TypeRecord : Model { public override string Table => "types"; public override bool Timestamps => false; }
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "nested-derived-joins.json")));
    public static IEnumerable<object[]> Cases()
    {
        using var doc = Fixture(); foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key); insert into users values (1),(2),(3),(4); create table profiles (id integer primary key,user_id integer,type_id integer,enabled integer); insert into profiles values (1,1,1,1),(2,2,2,1),(3,3,3,0),(4,4,4,1); create table types (id integer primary key,category_id integer,country_id integer); insert into types values (1,1,1),(2,2,2),(3,2,3),(4,3,9); create table countries (id integer primary key,planet_id integer); insert into countries values (1,1),(2,2),(3,3); create table planets (id integer primary key,settled integer); insert into planets values (1,1),(2,0),(3,1)";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedNestedDerivedTables(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users"); var inner = row.GetProperty("inner").GetString()!; var grandchild = row.GetProperty("grandchild").GetBoolean();
        Action<SqliteQueryBuilder> build = q => q.From("types").Select("id", "category_id", "country_id").Where("category_id", ">=", 2);
        var raw = new SqliteQueryBuilder(); build(raw);
        var modelSource = new ModelQuery<TypeRecord>(db).Select("id", "category_id", "country_id").Where("category_id", ">=", 2);
        var derived = new SqliteQueryBuilder().FromSub(new SqliteQueryBuilder("types").Where("category_id", ">=", 2), "eligible").Select("eligible.id", "eligible.category_id", "eligible.country_id").Where("eligible.id", "<=", 4);
        var union = new SqliteQueryBuilder("types").Select("id", "category_id", "country_id").Where("id", 2).UnionAll(new SqliteQueryBuilder("types").Select("id", "category_id", "country_id").Where("id", 3));
        dynamic source = row.GetProperty("source").GetString() switch { "raw" => (object)raw, "callback" => build, "model" => modelSource, "derived" => derived, "union" => union, _ => throw new InvalidOperationException() };
        Action<SqliteJoinClause> configure = parent =>
        {
            parent.On("users.id", "profiles.user_id"); if (row.GetProperty("bindingOrder").GetString() == "before") parent.Where("profiles.enabled", 1);
            Action<SqliteJoinClause> configureChild = child =>
            {
                child.On("profiles.type_id", "types.id").Where("types.id", ">", 0);
                if (grandchild) child.LeftJoin("countries", country => country.On("types.country_id", "countries.id").Join("planets", planet => planet.On("countries.planet_id", "planets.id").Where("planets.settled", 1)));
            };
            object result = inner switch { "inner" => parent.JoinSub(source, "types", configureChild), "left" => parent.LeftJoinSub(source, "types", configureChild), "right" => parent.RightJoinSub(source, "types", configureChild), "cross" => parent.CrossJoinSub(source, "types"), _ => throw new InvalidOperationException() };
            Assert.Same(parent, result); if (row.GetProperty("bindingOrder").GetString() == "after") parent.Where("profiles.enabled", 1);
        };
        var left = row.GetProperty("outer").GetString() == "left";
        if (isModel) Assert.Same(model, left ? model.LeftJoin("profiles", configure) : model.Join("profiles", configure));
        else Assert.Same(query, left ? query.LeftJoin("profiles", configure) : query.Join("profiles", configure));
        query.Select("users.id as user_id", "profiles.id as profile_id", "types.id as type_id"); if (grandchild) query.AddSelect("countries.id as country_id", "planets.id as planet_id"); query.Where("users.id", ">", 0);
        Assert.Equal(row.GetProperty("sql").GetString(), query.ToRawSql()); using var command = query.CreateCommand(db);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(command.Parameters.Cast<DbParameter>().Select(p => p.Value is DBNull ? null : p.Value)));
        Assert.Equal(command.Parameters.Count, command.Parameters.Cast<DbParameter>().Select(p => p.ParameterName).Distinct().Count());
        query.OrderBy("user_id").OrderBy("profile_id").OrderBy("type_id"); if (grandchild) query.OrderBy("country_id").OrderBy("planet_id");
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("rows")), JsonSerializer.Serialize(query.Get(db)));
    }
    [Fact]
    public void MatchesNativeSourceCallbackOrderAtBothLevels()
    {
        using var fixture = Fixture();
        foreach (var shape in new[] { "root", "nested" })
        {
            var order = new List<string>();
            var source = new SqliteQueryBuilder("types").Select("id").BeforeQuery(q => { order.Add("source"); q.Where("category_id", ">=", 2); });
            Action<SqliteJoinClause> configure = join => { order.Add("conditions"); join.On("profiles.type_id", "picked.id"); };
            if (shape == "root") new SqliteQueryBuilder("profiles").JoinSub(source, "picked", configure);
            else new SqliteQueryBuilder("users").Join("profiles", parent => parent.On("users.id", "profiles.user_id").JoinSub(source, "picked", configure));
            Assert.Equal(fixture.RootElement.GetProperty("callbackOrder").GetProperty(shape).EnumerateArray().Select(v => v.GetString()), order);
            Assert.Empty(source.BeforeQueryCallbacks);
        }
    }
    [Fact]
    public void AllSourceFormsSupportComparisonAndEqualityShorthands()
    {
        using var db = Database(); var raw = new SqliteQueryBuilder("types").Where("category_id", ">=", 2);
        object[] sources = [raw, (Action<SqliteQueryBuilder>)(q => q.From("types").Where("category_id", ">=", 2)), new ModelQuery<TypeRecord>(db).Where("category_id", ">=", 2)];
        foreach (dynamic source in sources)
        {
            var query = new SqliteQueryBuilder("users").Join("profiles", parent =>
            {
                parent.On("users.id", "profiles.user_id");
                parent.JoinSub(source, "one", "profiles.type_id", "one.id"); parent.JoinSub(source, "two", "profiles.type_id", "=", "two.id");
                parent.LeftJoinSub(source, "three", "profiles.type_id", "three.id"); parent.LeftJoinSub(source, "four", "profiles.type_id", "=", "four.id");
                parent.RightJoinSub(source, "five", "profiles.type_id", "five.id"); parent.RightJoinSub(source, "six", "profiles.type_id", "=", "six.id");
            });
            using var command = query.CreateCommand(db); Assert.Equal(6, command.Parameters.Count);
            Assert.Equal(6, command.Parameters.Cast<DbParameter>().Select(p => p.ParameterName).Distinct().Count());
        }
    }
    [Fact]
    public void RejectedConditionCallbacksDoNotLeakSourceBindings()
    {
        using var db = Database(); var source = new SqliteQueryBuilder("types").Where("category_id", ">=", 2);
        var query = new SqliteQueryBuilder("users").Where("id", 1); var before = query.ToRawSql();
        Assert.Throws<InvalidOperationException>(() => query.JoinSub(source, "picked", _ => throw new InvalidOperationException("stop")));
        Assert.Equal(before, query.ToRawSql()); using var command = query.CreateCommand(db); Assert.Single(command.Parameters);
        SqliteJoinClause? clause = null; new SqliteQueryBuilder("users").Join("profiles", join => { clause = join; join.On("users.id", "profiles.user_id"); });
        Assert.NotNull(clause); var table = clause.CompileTable("\"profiles\"");
        Assert.Throws<InvalidOperationException>(() => clause.JoinSub(source, "picked", _ => throw new InvalidOperationException("stop")));
        Assert.Equal(table, clause.CompileTable("\"profiles\"")); Assert.Empty(clause.Bindings);
        Assert.Throws<ArgumentException>(() => clause.LeftJoinSub(source, "", "profiles.type_id", "picked.id"));
        Assert.Throws<ArgumentNullException>(() => clause.RightJoinSub((SqliteQueryBuilder)null!, "picked", "a", "b"));
    }
}
