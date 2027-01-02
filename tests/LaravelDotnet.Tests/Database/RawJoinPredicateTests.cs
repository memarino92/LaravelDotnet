using System.Data.Common;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class RawJoinPredicateTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class MutableExpression(string sql) : ISqlExpression { public string Sql { get; set; } = sql; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "raw-join-predicates.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key); insert into users values (1),(2),(3),(4); create table contacts (id integer primary key,user_id integer,role text,disabled integer,created_at text,score integer,note text); insert into contacts values (1,1,'admin',0,'2016-01-01',10,'@p0'),(2,2,'user',null,'2015-01-01',20,'?'),(3,3,'user',1,'2016-02-01',null,'z'),(4,4,'admin',1,null,30,'alpha')";
        command.ExecuteNonQuery(); return db;
    }
    private static string PreparedSql(string sql)
    {
        const string tokens = """'(?:''|[^'])*'|"(?:""|[^"])*"|\x60(?:\x60\x60|[^\x60])*\x60|\[[^\]]*\]|--[^\r\n]*|/\*[\s\S]*?\*/|@[A-Za-z_][A-Za-z0-9_]*""";
        return Regex.Replace(sql, tokens, match => match.Value.StartsWith('@') ? "?" : match.Value);
    }
    private static void Apply(SqliteJoinClause join, string sql, object?[] values, bool or, bool expression)
    {
        join.Where("contacts.id", ">", or ? 3 : 0);
        if (expression) { if (or) join.OrWhereRaw(new MutableExpression(sql), values); else join.WhereRaw(new MutableExpression(sql), values); }
        else { if (or) join.OrWhereRaw(sql, values); else join.WhereRaw(sql, values); }
    }
    private static void Apply(SqliteQueryBuilder query, string sql, object?[] values, bool or, bool expression)
    {
        query.Where("users.id", ">", or ? 3 : 0);
        if (expression) { if (or) query.OrWhereRaw(new MutableExpression(sql), values); else query.WhereRaw(new MutableExpression(sql), values); }
        else { if (or) query.OrWhereRaw(sql, values); else query.WhereRaw(sql, values); }
    }
    private static void Apply(ModelQuery<User> query, string sql, object?[] values, bool or, bool expression)
    {
        query.Where("users.id", ">", or ? 3 : 0);
        if (expression) { if (or) query.OrWhereRaw(new MutableExpression(sql), values); else query.WhereRaw(new MutableExpression(sql), values); }
        else { if (or) query.OrWhereRaw(sql, values); else query.WhereRaw(sql, values); }
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedAdvancedRawConditions(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        using var db = Database(); var model = new ModelQuery<User>(db); var isModel = row.GetProperty("kind").GetString() == "model";
        var query = isModel ? model.QueryBuilder : new SqliteQueryBuilder("users"); var or = row.GetProperty("or").GetBoolean(); var nested = row.GetProperty("nested").GetBoolean();
        var expression = row.GetProperty("contract").GetString() == "expression"; var sql = row.GetProperty("fragment").GetString()!;
        var values = row.GetProperty("values").EnumerateArray().Select(v => v.ValueKind switch { JsonValueKind.Number => (object?)v.GetInt64(), JsonValueKind.String => v.GetString(), JsonValueKind.Null => null, _ => throw new InvalidOperationException() }).ToArray();
        var inJoin = row.GetProperty("location").GetString() == "join";
        Action<SqliteJoinClause> configure = join =>
        {
            join.On("users.id", "contacts.user_id");
            if (inJoin) { if (nested) join.Where(group => Apply(group, sql, values, or, expression)); else Apply(join, sql, values, or, expression); }
        };
        var left = row.GetProperty("join").GetString() == "left";
        if (isModel) Assert.Same(model, left ? model.LeftJoin("contacts", configure) : model.Join("contacts", configure));
        else Assert.Same(query, left ? query.LeftJoin("contacts", configure) : query.Join("contacts", configure));
        if (!inJoin)
        {
            if (isModel) { if (nested) model.Where(group => Apply(group, sql, values, or, expression)); else Apply(model, sql, values, or, expression); }
            else { if (nested) query.Where(group => Apply(group, sql, values, or, expression)); else Apply(query, sql, values, or, expression); }
        }
        query.Where("users.id", ">", 0).Select("users.id as user_id", "contacts.id as contact_id");
        Assert.Equal(row.GetProperty("sql").GetString(), PreparedSql(query.ToSql())); using var command = query.CreateCommand(db);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(command.Parameters.Cast<DbParameter>().Select(p => p.Value is DBNull ? null : p.Value)));
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("rows")), JsonSerializer.Serialize(query.OrderBy("user_id").OrderBy("contact_id").Get(db)));
    }
    [Fact]
    public void CapturesSqlAndValuesAndValidatesBeforeBinding()
    {
        using var db = Database(); var sql = new MutableExpression("users.id = ?"); var value = new MutableExpression("2");
        var query = new SqliteQueryBuilder("users").WhereRaw(sql, value); sql.Sql = "0 = 1"; value.Sql = "3";
        Assert.Equal("select * from \"users\" where users.id = 2", query.ToRawSql()); Assert.Single(query.Get(db));
        var before = query.ToRawSql();
        Assert.Throws<ArgumentException>(() => query.OrWhereRaw("users.id = ? or users.id = ?", 1, new MutableExpression("")));
        Assert.Throws<ArgumentException>(() => query.WhereRaw("users.id = ?1", 2));
        Assert.Throws<ArgumentNullException>(() => query.WhereRaw((ISqlExpression)null!));
        Assert.Equal(before, query.ToRawSql()); using var command = query.CreateCommand(db); Assert.Empty(command.Parameters);
        SqliteJoinClause? clause = null;
        new SqliteQueryBuilder("users").Join("contacts", join => { clause = join; join.On("users.id", "contacts.user_id").WhereRaw("contacts.score >= ?", 10); });
        Assert.NotNull(clause); var conditions = clause.Compile();
        Assert.Throws<ArgumentException>(() => clause.WhereRaw("contacts.score > ? and contacts.role = ?", 20));
        Assert.Throws<ArgumentException>(() => clause.OrWhereRaw(new SqlExpression("contacts.score > ? and contacts.role = ?"), 20, new MutableExpression("")));
        Assert.Equal(conditions, clause.Compile()); Assert.Single(clause.Bindings);
        var model = new ModelQuery<User>(db).WhereRaw(new SqlConditionExpression("users.id = 2")); Assert.Single(model.Get());
        Assert.Same(model, model.OrWhereRaw(new SqlExpression("users.id = ?"), 3)); Assert.Equal(2, model.Get().Count);
    }
}
