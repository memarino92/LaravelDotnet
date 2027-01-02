using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class SubqueryMembershipTests
{
    private class User : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
    }
    private sealed class LimitedUser : User
    {
        public static void Boot() => AddGlobalScope<LimitedUser>("limit", query => query.Limit(1));
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using var command = db.CreateCommand(); command.CommandText = "create table users (id integer primary key, age integer); insert into users values (1,20),(2,26),(3,30),(4,40),(5,50)"; command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "subquery-membership.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static void Configure(SqliteQueryBuilder source, string shape, int age)
    {
        source.From("users", "source").Select("source.id").Where("source.age", ">", age);
        switch (shape)
        {
            case "limited": source.OrderBy("source.id").Limit(3); break;
            case "empty": source.Where("source.id", -1); break;
            case "null": source.Select(Array.Empty<string>()).SelectRaw("null"); break;
            case "union": source.UnionAll(new SqliteQueryBuilder().SelectRaw("?", 1)); break;
            case "correlated": source.WhereColumn("source.id", "users.id"); break;
        }
    }
    [Theory, MemberData(nameof(Cases))]
    public void MembershipSqlBindingsAndRowsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var db = Database(); var models = Model.Query<User>(db); var model = row.GetProperty("kind").GetString() == "model";
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("users"); var method = row.GetProperty("method").GetString()!;
        query.Where("users.id", method.StartsWith("or", StringComparison.Ordinal) ? -1 : 2);
        var shape = row.GetProperty("shape").GetString()!; var age = row.GetProperty("age").GetInt32();
        var source = new SqliteQueryBuilder(); Configure(source, shape, age);
        var sourceKind = row.GetProperty("sourceKind").GetString();
        if (sourceKind == "model")
        {
            var child = Model.Query<User>(db); Configure(child.QueryBuilder, shape, age);
            if (model)
            {
                switch (method)
                {
                    case "whereIn": models.WhereIn("users.id", child); break;
                    case "whereNotIn": models.WhereNotIn("users.id", child); break;
                    case "orWhereIn": models.OrWhereIn("users.id", child); break;
                    default: models.OrWhereNotIn("users.id", child); break;
                }
            }
            else AddBuilder(query, method, child.ToBase());
        }
        else if (sourceKind == "callback")
        {
            Action<SqliteQueryBuilder> configure = q => Configure(q, shape, age);
            if (model)
            {
                switch (method)
                {
                    case "whereIn": models.WhereIn("users.id", configure); break;
                    case "whereNotIn": models.WhereNotIn("users.id", configure); break;
                    case "orWhereIn": models.OrWhereIn("users.id", configure); break;
                    default: models.OrWhereNotIn("users.id", configure); break;
                }
            }
            else switch (method)
            {
                case "whereIn": query.WhereIn("users.id", configure); break;
                case "whereNotIn": query.WhereNotIn("users.id", configure); break;
                case "orWhereIn": query.OrWhereIn("users.id", configure); break;
                default: query.OrWhereNotIn("users.id", configure); break;
            }
        }
        else if (model)
        {
            switch (method)
            {
                case "whereIn": models.WhereIn("users.id", source); break;
                case "whereNotIn": models.WhereNotIn("users.id", source); break;
                case "orWhereIn": models.OrWhereIn("users.id", source); break;
                default: models.OrWhereNotIn("users.id", source); break;
            }
        }
        else AddBuilder(query, method, source);
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value);
        var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        var ids = model ? models.OrderBy("users.id").Get().Select(p => Convert.ToInt64(p["id"])) : query.OrderBy("users.id").Get(db).Select(p => Convert.ToInt64(p["id"]));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(v => v.GetInt64()), ids);
    }
    private static void AddBuilder(SqliteQueryBuilder query, string method, SqliteQueryBuilder source)
    {
        switch (method)
        {
            case "whereIn": query.WhereIn("users.id", source); break;
            case "whereNotIn": query.WhereNotIn("users.id", source); break;
            case "orWhereIn": query.OrWhereIn("users.id", source); break;
            default: query.OrWhereNotIn("users.id", source); break;
        }
    }
    [Fact]
    public void SourcesSnapshotAndFromReplacementDiscardsPreviousSourceBindings()
    {
        using var db = Database();
        var source = new SqliteQueryBuilder("users").Select("id").Where("age", ">", 25);
        var query = new SqliteQueryBuilder("users").WhereIn("id", source); var clone = query.Clone(); source.Where("id", -1);
        Assert.Equal(4, query.Get(db).Count); Assert.Equal(4, clone.Get(db).Count);
        var replacement = new SqliteQueryBuilder().FromSub(source, "old").From("users", "u").Select("u.id").OrderBy("u.id");
        using var command = replacement.CreateCommand(db); Assert.Empty(command.Parameters.Cast<DbParameter>());
        Assert.Equal(5, replacement.Clone().Get(db).Count);
        Assert.Single(Model.Query<User>(db).WhereIn("id", new[] { 1, 2 }).WhereNotIn("id", new[] { 2 }).Get());
        Assert.Single(Model.Query<User>(db).OrWhereIn("id", new[] { 1 }).Get());
        var scoped = Model.Query<LimitedUser>(db).Where("age", ">", 25);
        scoped.QueryBuilder.Select("id");
        var scopedRows = Model.Query<User>(db).WhereIn("id", scoped).Get();
        Assert.Equal(2L, Assert.Single(scopedRows)["id"]);
    }
}
