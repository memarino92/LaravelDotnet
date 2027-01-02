using System.Data.Common;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class JoinExistenceTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class TypeRecord : Model { public override string Table => "types"; public override bool Timestamps => false; public override bool UsesSoftDeletes => true; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "join-existence.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key); insert into users values (1),(2),(3),(4); create table profiles (id integer primary key,user_id integer,type_id integer); insert into profiles values (1,1,1),(2,2,2),(3,3,3),(4,4,4); create table types (id integer primary key,category_id integer,level_id integer,deleted_at text); insert into types values (1,1,1,null),(2,2,1,null),(3,2,2,'2001-01-01'),(4,2,3,null); create table levels (id integer primary key,active integer); insert into levels values (1,1),(2,0),(3,1)";
        command.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedCorrelatedJoinExistence(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users"); var or = row.GetProperty("or").GetBoolean(); var not = row.GetProperty("not").GetBoolean();
        var sourceKind = row.GetProperty("source").GetString()!;
        Action<SqliteQueryBuilder> configureSource = q => q.From("types").SelectRaw("1").WhereRaw("types.id = profiles.type_id").Where("category_id", 2).WhereNull("types.deleted_at");
        var raw = new SqliteQueryBuilder(); configureSource(raw); if (sourceKind == "nested") raw.WhereIn("level_id", new SqliteQueryBuilder("levels").Select("id").Where("active", true));
        var modelSource = new ModelQuery<TypeRecord>(db).SelectRaw("1");
        modelSource.QueryBuilder.WhereRaw("types.id = profiles.type_id").Where("category_id", 2);
        if (sourceKind == "model-unscoped") modelSource.WithTrashed();
        dynamic source = sourceKind switch { "raw" or "nested" => (object)raw, "callback" => configureSource, "model-scoped" or "model-unscoped" => modelSource, _ => throw new InvalidOperationException() };
        Action<SqliteJoinClause> configure = join =>
        {
            join.On("users.id", "profiles.user_id");
            object result = (or, not) switch { (false, false) => join.WhereExists(source), (false, true) => join.WhereNotExists(source), (true, false) => join.OrWhereExists(source), (true, true) => join.OrWhereNotExists(source) };
            Assert.Same(join, result);
        };
        if (isModel) Assert.Same(model, row.GetProperty("join").GetString() == "left" ? model.LeftJoin("profiles", configure) : model.Join("profiles", configure));
        else Assert.Same(query, row.GetProperty("join").GetString() == "left" ? query.LeftJoin("profiles", configure) : query.Join("profiles", configure));
        query.Where("users.id", ">", 0).Select("users.id as user_id", "profiles.id as profile_id");
        var expectedSql = row.GetProperty("sql").GetString()!; var actualSql = query.ToRawSql();
        if (sourceKind == "model-scoped")
        {
            static string NormalizeScope(string sql) => sql.Replace("\"types\".\"deleted_at\"", "\"deleted_at\"")
                .Replace("where (types.id = profiles.type_id and \"category_id\" = 2) and \"deleted_at\" is null", "where types.id = profiles.type_id and \"category_id\" = 2 and \"deleted_at\" is null");
            expectedSql = NormalizeScope(expectedSql); actualSql = NormalizeScope(actualSql);
        }
        Assert.Equal(expectedSql, actualSql);
        using var command = query.CreateCommand(db);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(command.Parameters.Cast<DbParameter>().Select(p => p.Value is DBNull ? null : p.Value)));
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("rows")), JsonSerializer.Serialize(query.OrderBy("user_id").OrderBy("profile_id").Get(db)));
    }
    [Fact]
    public void AppliesCallbacksAndSnapshotsSqlWithoutReplacingComments()
    {
        using var db = Database(); var calls = 0;
        var source = new SqliteQueryBuilder("types").SelectRaw("1 /* @p0 */").WhereRaw("types.id = profiles.type_id").BeforeQuery(q => { calls++; q.Where("category_id", 2); });
        var query = new SqliteQueryBuilder("users").Join("profiles", join => join.On("users.id", "profiles.user_id").WhereExists(source));
        Assert.Equal(1, calls); Assert.Empty(source.BeforeQueryCallbacks); var before = query.ToRawSql(); source.Where("category_id", 99);
        Assert.Equal(before, query.ToRawSql()); Assert.Contains("/* @p0 */", before); Assert.Equal(3, query.Get(db).Count);
    }
    [Fact]
    public void KeepsNestedScopesIndependentAndValidatesSources()
    {
        using var db = Database();
        Assert.Throws<ArgumentNullException>(() => new SqliteQueryBuilder("users").Join("profiles", join => join.WhereExists((SqliteQueryBuilder)null!)));
        Assert.Throws<ArgumentNullException>(() => new SqliteQueryBuilder("users").Join("profiles", join => join.WhereNotExists((Action<SqliteQueryBuilder>)null!)));
        Assert.Throws<ArgumentNullException>(() => new SqliteQueryBuilder("users").Join("profiles", join => join.OrWhereExists((ModelQuery<TypeRecord>)null!)));
        var query = new SqliteQueryBuilder("users").Join("profiles", join => join.On("users.id", "profiles.user_id").Where(group => group.WhereExists(q => q.From("types").Where("category_id", 2)).OrWhereNotExists(q => q.From("types").Where("category_id", 99))));
        Assert.Equal(4, query.Get(db).Count); using var command = query.CreateCommand(db);
        Assert.Equal(2, command.Parameters.Count); Assert.Equal(2, command.Parameters.Cast<DbParameter>().Select(p => p.ParameterName).Distinct().Count());
    }
}
