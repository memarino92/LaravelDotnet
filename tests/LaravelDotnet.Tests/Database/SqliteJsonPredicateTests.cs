using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class SqliteJsonPredicateTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private static readonly string Fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqlite-json-predicates.json");
    private static readonly Lazy<string?[]> Documents = new(() =>
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Fixture));
        return document.RootElement.GetProperty("documents").EnumerateArray().Select(value => value.GetString()).ToArray();
    });
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key, options text)"; command.ExecuteNonQuery();
        command.CommandText = "insert into users values (@id,@options)"; command.Parameters.AddWithValue("@id", 0); command.Parameters.AddWithValue("@options", "");
        for (var index = 0; index < Documents.Value.Length; index++) { command.Parameters[0].Value = index+1; command.Parameters[1].Value = (object?)Documents.Value[index] ?? DBNull.Value; command.ExecuteNonQuery(); }
        return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Fixture)); var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    public static IEnumerable<object[]> Selectors()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Fixture));
        foreach (var row in document.RootElement.GetProperty("selectors").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static string Sql(string value)
    {
        const string tokens = """'(?:''|[^'])*'|"(?:""|[^"])*"|\x60(?:\x60\x60|[^\x60])*\x60|\[[^\]]*\]|--[^\r\n]*|/\*[\s\S]*?\*/|@[A-Za-z_][A-Za-z0-9_]*""";
        return Regex.Replace(value, tokens, match => match.Value.StartsWith('@') ? "?" : match.Value);
    }
    [Theory, MemberData(nameof(Cases))]
    public void JsonPredicateSqlBindingsAndResultsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var inner = Database(); using var db = new CountingDbConnection(inner); var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<User>(db);
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("users"); if (row.GetProperty("baseline").GetBoolean()) query.Where("id", 0);
        var method = row.GetProperty("method").GetString()!; var column = row.GetProperty("column").GetString()!;
        object? value = row.GetProperty("expression").GetBoolean() ? new SqlExpression(row.GetProperty("value").GetString()!) : row.GetProperty("value");
        object[] args; Type[] types;
        if (method.Contains("Length", StringComparison.Ordinal)) { args = [column, row.GetProperty("comparison").GetString()!, value!]; types = [typeof(string), typeof(string), typeof(object)]; }
        else if (method.Contains("Key", StringComparison.Ordinal)) { args = [column]; types = [typeof(string)]; }
        else { args = [column, value!]; types = [typeof(string), typeof(object)]; }
        object target = model ? models : query; var same = ReferenceEquals(target, target.GetType().GetMethod(method, types)!.Invoke(target, args));
        query.Select("id").OrderBy("id"); var sql = Sql(query.ToSql()); using var command = query.CreateCommand(db);
        var bindings = command.Parameters.Cast<System.Data.Common.DbParameter>().Select(parameter => parameter.Value is DBNull ? null : parameter.Value).ToArray(); var before = db.ReaderCount;
        var ids = model ? models.Get().Select(item => item["id"]).ToArray() : query.Get(db).Select(item => item["id"]).ToArray();
        var actual = new { same, sql, bindings, before, ids, queries = db.ReaderCount };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("expected").GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + row.GetProperty("expected") + " Actual: " + JsonSerializer.Serialize(actual)); Assert.Equal(0, db.ScalarCount);
    }
    [Theory, MemberData(nameof(Selectors))]
    public void JsonArrowProjectionNullAndValueComparisonsMatchLaravel(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement; var column = row.GetProperty("column").GetString()!; using var db = Database();
        var query = new SqliteQueryBuilder("users").Select("id", column+" as selected").OrderBy("id"); Assert.Equal(row.GetProperty("sql").GetString(), query.ToSql());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), JsonSerializer.SerializeToNode(query.Get(db))));
        Assert.Equal(row.GetProperty("nullIds").EnumerateArray().Select(value => value.GetInt64()), new SqliteQueryBuilder("users").WhereNull(column).OrderBy("id").Get(db).Select(item => (long)item["id"]!));
        Assert.Equal(row.GetProperty("valueIds").EnumerateArray().Select(value => value.GetInt64()), new SqliteQueryBuilder("users").Where(column, "en").OrderBy("id").Get(db).Select(item => (long)item["id"]!));
    }
    [Fact]
    public void JsonValuesAreSnapshotsAndStructuredContainmentFailsBeforeBinding()
    {
        using var db = Database(); var query = new SqliteQueryBuilder("users");
        using (var value = JsonDocument.Parse("\"en\"")) query.WhereJsonContains("options->langs", value.RootElement);
        Assert.Equal(1L, Assert.Single(query.Get(db))["id"]);
        Assert.Throws<ArgumentException>(() => new SqliteQueryBuilder("users").WhereJsonContains("options->langs", new[] { "en", "fr" }));
        Assert.Throws<ArgumentException>(() => new SqliteQueryBuilder("users").WhereJsonLength("options", ">", null));
    }
    [Fact]
    public void JsonPredicateBindingsSurviveCloningAndImportedSubqueries()
    {
        using var db = Database(); var query = new SqliteQueryBuilder("users").Select("id").WhereJsonContains("options->langs", "en");
        var clone = query.Clone(); query.OrWhereJsonContains("options->langs", "fr");
        Assert.Equal(1L, Assert.Single(clone.Get(db))["id"]); Assert.Equal(2, query.Get(db).Count);
        var outer = new SqliteQueryBuilder("users").Select("users.id").JoinSub(clone, "selected", "selected.id", "users.id");
        Assert.Equal(1L, Assert.Single(outer.Get(db))["id"]);
    }
}
