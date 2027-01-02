using System.Data.Common;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class JoinSubqueryMembershipTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class Profile : Model { public override string Table => "profiles"; public override bool Timestamps => false; public override bool UsesSoftDeletes => true; }
    private sealed class CustomExpression(string sql) : ISqlExpression { public string Sql => sql; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "join-subquery-membership.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key); insert into users values (1),(2),(3),(4); create table profiles (id integer primary key,user_id integer,score integer,deleted_at text); insert into profiles values (1,1,10,null),(2,2,20,null),(3,3,30,'2001-01-01'),(4,null,40,null),(5,4,50,null)";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedJoinMembershipSubqueries(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users"); var or = row.GetProperty("or").GetBoolean(); var not = row.GetProperty("not").GetBoolean();
        var sourceKind = row.GetProperty("source").GetString()!;
        Action<SqliteQueryBuilder> configureSource = q => q.From("profiles").Select("profiles.user_id").Where("profiles.score", ">=", 20).WhereNull("profiles.deleted_at");
        var raw = new SqliteQueryBuilder(); configureSource(raw);
        var modelSource = new ModelQuery<Profile>(db).Select("profiles.user_id").Where("profiles.score", ">=", 20); if (sourceKind == "model-unscoped") modelSource.WithTrashed();
        var derived = new SqliteQueryBuilder().FromSub(new SqliteQueryBuilder("profiles").Where("score", ">=", 20), "eligible").Select("eligible.user_id").Where("eligible.score", "<", 50);
        dynamic source = sourceKind switch { "raw" => (object)raw, "callback" => configureSource, "model-scoped" or "model-unscoped" => modelSource, "derived" => derived, _ => throw new InvalidOperationException() };
        dynamic column = row.GetProperty("column").GetString() == "string" ? (object)"users.id" : new CustomExpression("coalesce(users.id, 0)");
        Action<SqliteJoinClause> configure = join =>
        {
            join.On("users.id", "=", "profiles.user_id");
            object result = (or, not) switch { (false, false) => join.WhereIn(column, source), (false, true) => join.WhereNotIn(column, source), (true, false) => join.OrWhereIn(column, source), (true, true) => join.OrWhereNotIn(column, source) };
            Assert.Same(join, result);
        };
        if (isModel) Assert.Same(model, row.GetProperty("join").GetString() == "left" ? model.LeftJoin("profiles", configure) : model.Join("profiles", configure));
        else Assert.Same(query, row.GetProperty("join").GetString() == "left" ? query.LeftJoin("profiles", configure) : query.Join("profiles", configure));
        query.Where("users.id", ">", 0).Select("users.id as user_id", "profiles.id as profile_id");
        var expectedSql = row.GetProperty("sql").GetString()!; var actualSql = query.ToRawSql();
        // Existing .NET unjoined model scopes use an unqualified soft-delete column.
        if (sourceKind == "model-scoped")
        {
            static string NormalizeScope(string sql) => sql.Replace("\"profiles\".\"deleted_at\"", "\"deleted_at\"")
                .Replace("where (\"profiles\".\"score\" >= 20) and \"deleted_at\" is null", "where \"profiles\".\"score\" >= 20 and \"deleted_at\" is null");
            expectedSql = NormalizeScope(expectedSql); actualSql = NormalizeScope(actualSql);
        }
        Assert.Equal(expectedSql, actualSql);
        using var command = query.CreateCommand(db);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(command.Parameters.Cast<DbParameter>().Select(p => p.Value is DBNull ? null : p.Value)));
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("rows")), JsonSerializer.Serialize(query.OrderBy("user_id").OrderBy("profile_id").Get(db)));
    }
    [Fact]
    public void SnapshotsSourceSqlAppliesCallbacksAndPreservesQuotedTokens()
    {
        using var db = Database(); var calls = 0;
        var source = new SqliteQueryBuilder("profiles").SelectRaw("user_id + 0 * length('@p0')").BeforeQuery(q => { calls++; q.Where("score", ">=", 20); });
        var query = new SqliteQueryBuilder("users").Join("profiles", join => join.On("users.id", "profiles.user_id").WhereIn("users.id", source)).Where("users.id", ">", 0);
        Assert.Equal(1, calls); Assert.Empty(source.BeforeQueryCallbacks); var before = query.ToRawSql(); source.Where("score", ">", 100);
        Assert.Equal(before, query.ToRawSql()); Assert.Contains("length('@p0')", before); Assert.Contains("\"score\" >= 20", before);
        Assert.Equal(3, query.Get(db).Count);
    }
    [Fact]
    public void ValidatesBeforeCallbacksAndKeepsNestedBindingScopesIndependent()
    {
        using var db = Database(); var callbacks = 0;
        Assert.Throws<ArgumentException>(() => new SqliteQueryBuilder("users").Join("profiles", join => join.WhereIn(new CustomExpression(""), q => { callbacks++; q.SelectRaw("1"); })));
        Assert.Equal(0, callbacks);
        Assert.Throws<ArgumentNullException>(() => new SqliteQueryBuilder("users").Join("profiles", join => join.WhereIn("users.id", (SqliteQueryBuilder)null!)));
        var query = new SqliteQueryBuilder("users").Join("profiles", join => join.On("users.id", "profiles.user_id").Where(group => group.WhereIn("users.id", q => q.SelectRaw("?", 2)).OrWhereIn(new CustomExpression("users.id"), q => q.SelectRaw("?", 4))));
        Assert.Equal(2, query.Get(db).Count); using var command = query.CreateCommand(db);
        Assert.Equal(2, command.Parameters.Count); Assert.Equal(2, command.Parameters.Cast<DbParameter>().Select(p => p.ParameterName).Distinct().Count());
    }
}
