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
public sealed class SqlExpressionContractTests
{
    private sealed class CustomExpression(string sql) : ISqlExpression { public string Sql => sql; }
    private class Item : Model { public override string Table => "items"; public override bool Timestamps => false; }
    private class Parent : Model { public override string Table => "parents"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table items (id integer primary key, created_at text, name text, options text, parent_id integer, score integer); create table parents (id integer primary key, name text); insert into parents values (1,'A'),(2,'B'); insert into items values (1,'2020-01-01 12:00:00','one','{\"list\":[1,2]}',1,1),(2,'2020-01-02 13:00:00','two','{\"list\":[3]}',1,3),(3,null,null,null,2,null)";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "expression-contracts.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static (string Sql, object?[] Bindings) Trace(DbCommand command)
    {
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value is DBNull ? null : p.Value); var bindings = new List<object?>();
        const string tokens = """'(?:''|[^'])*'|"(?:""|[^"])*"|\x60(?:\x60\x60|[^\x60])*\x60|\[[^\]]*\]|--[^\r\n]*|/\*[\s\S]*?\*/|@[A-Za-z_][A-Za-z0-9_]*""";
        var sql = Regex.Replace(command.CommandText, tokens, match => { if (!match.Value.StartsWith('@')) return match.Value; bindings.Add(parameters[match.Value]); return "?"; });
        return (sql, bindings.ToArray());
    }
    private static void Read(SqliteQueryBuilder query, string operation, Func<string, ISqlExpression> make)
    {
        switch (operation)
        {
            case "where-value": query.Where("score", make("3")); break;
            case "where-left": query.Where(make("score + 1"), ">", 3); break;
            case "where-left-short": query.Where(make("score + 1"), 2); break;
            case "or-where-left": query.OrWhere(make("score + 1"), ">", 3); break;
            case "or-where-left-short": query.OrWhere(make("score + 1"), 2); break;
            case "in": query.WhereIn("score", new[] { make("1"), make("3") }); break;
            case "range": query.WhereBetweenColumns(make("score"), make("1"), make("3")); break;
            case "date": query.WhereDate("created_at", make("'2020-01-01'")); break;
            case "time": query.WhereTime("created_at", make("'12:00:00'")); break;
            case "day": query.WhereDay("created_at", make("'01'")); break;
            case "month": query.WhereMonth("created_at", make("'01'")); break;
            case "year": query.WhereYear("created_at", make("2020")); break;
            case "json-contains": query.WhereJsonContains("options->list", make("1")); break;
            case "json-length": query.WhereJsonLength("options->list", make("2")); break;
            case "projection": query.Select("id").SelectExpression(make("score + 1"), "computed"); break;
            case "order": query.OrderBy(make("score + 1"), "desc"); break;
            default: query.OrderByDesc(make("score + 1")); break;
        }
    }
    private static void Read(ModelQuery<Item> query, string operation, Func<string, ISqlExpression> make)
    {
        switch (operation)
        {
            case "where-left": query.Where(make("score + 1"), ">", 3); break;
            case "where-left-short": query.Where(make("score + 1"), 2); break;
            case "or-where-left": query.OrWhere(make("score + 1"), ">", 3); break;
            case "or-where-left-short": query.OrWhere(make("score + 1"), 2); break;
            case "projection": query.Select("id").SelectExpression(make("score + 1"), "computed"); break;
            case "order": query.OrderBy(make("score + 1"), "desc"); break;
            case "order-desc": query.OrderByDesc(make("score + 1")); break;
            default: Read(query.QueryBuilder, operation, make); break;
        }
    }
    private static Dictionary<string, object?> Row(Func<string, ISqlExpression> make, int id, string score) => new()
    {
        ["created_at"] = make("'2020-01-03 14:00:00'"), ["id"] = make(id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ["name"] = make("lower('HELLO')"), ["options"] = "{\"list\":[]}", ["parent_id"] = 2, ["score"] = make(score)
    };
    [Theory, MemberData(nameof(Cases))]
    public void ExpressionContractsMatchNativeSqlBindingsAndRows(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var inner = Database(); using var db = new CountingDbConnection(inner);
        var operation = row.GetProperty("operation").GetString()!; var model = row.GetProperty("kind").GetString() == "model";
        Func<string, ISqlExpression> make = row.GetProperty("expressionKind").GetString() switch
        {
            "builtin" => sql => new SqlExpression(sql), "condition" => sql => new SqlConditionExpression(sql), _ => sql => new CustomExpression(sql)
        };
        (string Sql, object?[] Bindings)? trace = null; db.BeforeExecute = command => trace ??= Trace(command);
        JsonNode? items; long? result = null;
        if (operation.StartsWith("aggregate-", StringComparison.Ordinal))
        {
            var function = operation[10..];
            var parents = Model.Query<Parent>(db).WithAggregate<Item>("items", make("score + 1"), function, foreignKey: "parent_id").OrderBy("id").Get();
            items = JsonSerializer.SerializeToNode(parents.Select(p => p.ToDictionary()));
        }
        else if (operation is "insert" or "batch" or "insert-ignore" or "insert-id" or "upsert" or "update")
        {
            var models = Model.Query<Item>(db); var query = model ? models.QueryBuilder : new SqliteQueryBuilder("items");
            switch (operation)
            {
                case "insert": query.Insert(db, Row(make, 4, "2 + 2")); break;
                case "batch": query.Insert(db, new[] { Row(make, 4, "2 + 2"), Row(make, 5, "3 + 3") }); break;
                case "insert-ignore": query.InsertOrIgnore(db, Row(make, 1, "9")); break;
                case "insert-id": result = query.InsertGetId(db, Row(make, 4, "2 + 2")); break;
                case "upsert": if (model) models.Upsert(Row(make, 1, "9"), ["id"], ["score"]); else query.Upsert(db, new[] { Row(make, 1, "9") }, ["id"], ["score"]); break;
                default:
                    var values = new Dictionary<string, object?> { ["score"] = make("score + 5") };
                    if (model) models.Where("id", 1).Update(values); else query.Where("id", 1).Update(db, values);
                    break;
            }
            items = JsonSerializer.SerializeToNode(new SqliteQueryBuilder("items").OrderBy("id").Get(db));
        }
        else
        {
            var models = Model.Query<Item>(db); var query = model ? models.QueryBuilder : new SqliteQueryBuilder("items");
            query.Where("id", operation.StartsWith("or-", StringComparison.Ordinal) ? "=" : ">", operation.StartsWith("or-", StringComparison.Ordinal) ? 1 : 0);
            if (model) Read(models, operation, make); else Read(query, operation, make);
            query.OrderBy("id"); items = model ? JsonSerializer.SerializeToNode(models.Get().Select(p => p.ToDictionary())) : JsonSerializer.SerializeToNode(query.Get(db));
        }
        Assert.NotNull(trace); var actual = trace.Value;
        var sql = row.GetProperty("sql").GetString()!;
        if (operation == "insert-id") sql += " returning last_insert_rowid()";
        Assert.Equal(sql, actual.Sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(actual.Bindings)));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), items), "Expected: " + row.GetProperty("items") + " Actual: " + items);
        Assert.Equal(row.GetProperty("result").ValueKind == JsonValueKind.Null ? null : row.GetProperty("result").GetInt64(), result);
    }
    [Fact]
    public void ExpressionDefaultsReturningAndInvalidValuesUseTheContract()
    {
        using var db = Database(); var schema = new SqliteSchemaBuilder(db);
        schema.Create("defaults", table => table.Integer("value").Default(new CustomExpression("(1 + 1)")));
        using (var command = db.CreateCommand()) { command.CommandText = "insert into defaults default values"; command.ExecuteNonQuery(); }
        Assert.Equal(2L, Assert.Single(new SqliteQueryBuilder("defaults").Get(db))["value"]);
        var returned = new SqliteQueryBuilder("items").InsertOrIgnoreReturning(db, Row(sql => new CustomExpression(sql), 4, "2 + 2"), ["id", "score"]);
        Assert.Equal(4L, Assert.Single(returned)["score"]);
        Assert.Empty(new SqliteQueryBuilder("items").InsertOrIgnoreReturning(db, Row(sql => new CustomExpression(sql), 4, "2 + 2"), ["id"]));
        var query = new SqliteQueryBuilder("items").Where("id", ">", 0); var sqlBefore = query.ToSql();
        Assert.Throws<ArgumentException>(() => query.Where("score", new CustomExpression(""))); Assert.Equal(sqlBefore, query.ToSql());
    }
}
