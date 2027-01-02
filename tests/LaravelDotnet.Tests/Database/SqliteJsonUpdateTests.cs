using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class SqliteJsonUpdateTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private static readonly string Fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqlite-json-updates.json");
    private static readonly Lazy<string[]> Seed = new(() =>
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Fixture)); return document.RootElement.GetProperty("seed").EnumerateArray().Select(row => row.GetRawText()).ToArray();
    });
    private static object? Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Value(pair.Value)),
        JsonValueKind.Array => value.EnumerateArray().Select(Value).ToArray(), JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.GetRawText().StartsWith('-') && value.GetDouble() == 0 => value.GetDouble(),
        JsonValueKind.Number when value.TryGetInt64(out var number) => number, JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true, JsonValueKind.False => false, _ => null
    };
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key, name text, options text, meta text, group_id integer, created_at text); create table memberships (user_id integer, active integer); insert into memberships values (1,1),(2,0),(3,1)"; command.ExecuteNonQuery();
        foreach (var json in Seed.Value) { using var row = JsonDocument.Parse(json); new SqliteQueryBuilder("users").Insert(db, row.RootElement.EnumerateObject().ToDictionary(pair => pair.Name, pair => Value(pair.Value))); }
        return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Fixture)); var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static (string Sql, object?[] Bindings) Trace(DbCommand command)
    {
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(parameter => parameter.ParameterName, parameter => parameter.Value is DBNull ? null : parameter.Value);
        var values = new List<object?>();
        const string tokens = """'(?:''|[^'])*'|"(?:""|[^"])*"|\x60(?:\x60\x60|[^\x60])*\x60|\[[^\]]*\]|--[^\r\n]*|/\*[\s\S]*?\*/|@[A-Za-z_][A-Za-z0-9_]*""";
        var sql = Regex.Replace(command.CommandText, tokens, match => { if (!match.Value.StartsWith('@')) return match.Value; values.Add(parameters[match.Value]); return "?"; });
        return (sql, values.ToArray());
    }
    [Theory, MemberData(nameof(Cases))]
    public void JsonPatchUpdateSqlBindingsAndStoredRowsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var inner = Database(); using var db = new CountingDbConnection(inner);
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<User>(db); var query = model ? models.QueryBuilder : new SqliteQueryBuilder("users"); query.Where("id", "<=", row.GetProperty("target").GetInt32());
        switch (row.GetProperty("shape").GetString())
        {
            case "limit": query.OrderByDesc("id").Limit(1); break;
            case "join": query.Join("memberships", "users.id", "=", "memberships.user_id").Where("memberships.active", 1); break;
            case "json-filter": query.Where("options->[1]->enabled", true); break;
        }
        var values = row.GetProperty("values").EnumerateObject().ToDictionary(pair => pair.Name, pair => pair.Value.GetProperty("kind").GetString() switch
        {
            "expression" => (object?)new SqlExpression(pair.Value.GetProperty("value").GetString()!),
            "date" => DateTime.Parse(pair.Value.GetProperty("value").GetString()!, CultureInfo.InvariantCulture),
            _ => Value(pair.Value.GetProperty("value"))
        });
        string? sql = null; object?[]? bindings = null; var writes = 0;
        db.BeforeNonQuery = command => { var trace = Trace(command); sql = trace.Sql; bindings = trace.Bindings; writes++; };
        var affected = model ? models.Update(values) : query.Update(db, values);
        var rows = new SqliteQueryBuilder("users").OrderBy("id").Get(db);
        var actual = new { affected, sql, bindings, rows, queries = writes + db.ReaderCount };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("expected").GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + row.GetProperty("expected") + " Actual: " + JsonSerializer.Serialize(actual)); Assert.Equal(0, db.ScalarCount);
    }
    [Fact]
    public void JsonUpdatesUseCallerTransactionsAndPropagateInvalidDocumentFailures()
    {
        using var db = Database(); using var transaction = db.BeginTransaction();
        var query = Model.Query<User>(db, transaction).Where("id", 1);
        Assert.Equal(1, query.Update(new Dictionary<string, object?> { ["options->name"] = "transaction" }));
        Assert.Equal("transaction", new SqliteQueryBuilder("users").Select("options->name as name").Where("id", 1).First(db, transaction: transaction)!["name"]);
        transaction.Rollback(); Assert.Equal("old", new SqliteQueryBuilder("users").Select("options->name as name").Where("id", 1).First(db)!["name"]);
        new SqliteQueryBuilder("users").Where("id", 1).Update(db, new Dictionary<string, object?> { ["options"] = "invalid" });
        Assert.Throws<SqliteException>(() => new SqliteQueryBuilder("users").Where("id", 1).Update(db, new Dictionary<string, object?> { ["options->name"] = "fail" }));
    }
}
