using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;
using SupportCollection = LaravelDotnet.Support.Collection;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class IntegerMembershipTests
{
    private enum Status { Foo = 5 }
    private class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key); insert into users values (-9223372036854775808),(-2),(0),(1),(2),(3),(5),(10),(9223372036854775807)";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "integer-membership.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static object? Value(JsonElement descriptor)
    {
        if (descriptor.ValueKind == JsonValueKind.Array) return descriptor.EnumerateArray().Select(Value).ToArray();
        if (descriptor.ValueKind == JsonValueKind.Object && descriptor.TryGetProperty("kind", out var kind))
        {
            if (kind.GetString() == "enum") return Status.Foo;
            if (kind.GetString() == "float") return descriptor.GetProperty("value").GetString() switch
            {
                "INF" => double.PositiveInfinity, "-INF" => double.NegativeInfinity, "NAN" => double.NaN,
                var text => double.Parse(text!, CultureInfo.InvariantCulture)
            };
            return Value(descriptor.GetProperty("value"));
        }
        return descriptor.ValueKind switch
        {
            JsonValueKind.Object => descriptor.EnumerateObject().ToDictionary(p => p.Name, p => Value(p.Value)),
            JsonValueKind.String => descriptor.GetString(), JsonValueKind.Number => descriptor.GetInt64(),
            JsonValueKind.True => true, JsonValueKind.False => false, _ => null
        };
    }
    private static SqliteQueryBuilder Apply<TValue>(SqliteQueryBuilder query, string method, IEnumerable<TValue> values) => method switch
    {
        "whereIntegerInRaw" => query.WhereIntegerInRaw("id", values),
        "orWhereIntegerInRaw" => query.OrWhereIntegerInRaw("id", values),
        "whereIntegerNotInRaw" => query.WhereIntegerNotInRaw("id", values),
        _ => query.OrWhereIntegerNotInRaw("id", values)
    };
    private static ModelQuery<User> Apply<TValue>(ModelQuery<User> query, string method, IEnumerable<TValue> values) => method switch
    {
        "whereIntegerInRaw" => query.WhereIntegerInRaw("id", values),
        "orWhereIntegerInRaw" => query.OrWhereIntegerInRaw("id", values),
        "whereIntegerNotInRaw" => query.WhereIntegerNotInRaw("id", values),
        _ => query.OrWhereIntegerNotInRaw("id", values)
    };
    [Theory, MemberData(nameof(Cases))]
    public void IntegerSqlBindingsAndRowsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<User>(db);
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("users"); query.Where("id", ">=", row.GetProperty("minimum").GetInt32());
        var values = (object?[])Value(row.GetProperty("values"))!; var method = row.GetProperty("method").GetString()!;
        if (row.GetProperty("container").GetString() == "collection")
        {
            var collection = new SupportCollection(values); if (model) Assert.Same(models, Apply(models, method, collection)); else Assert.Same(query, Apply(query, method, collection));
        }
        else if (model) Assert.Same(models, Apply(models, method, values)); else Assert.Same(query, Apply(query, method, values));
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value); var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        var ids = model ? models.OrderBy("id").Get().Select(p => Convert.ToInt64(p["id"])) : query.OrderBy("id").Get(db).Select(p => Convert.ToInt64(p["id"]));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(v => v.GetInt64()), ids);
    }
    [Fact]
    public void LargeListsAvoidVariableLimitsAndEnumerateSourcesOnce()
    {
        using var db = Database();
        var large = new SqliteQueryBuilder("users").WhereIntegerInRaw("id", Enumerable.Range(1, 50_000));
        using var command = large.CreateCommand(db); Assert.Empty(command.Parameters.Cast<DbParameter>()); Assert.Equal(5, large.Count(db));
        var enumerated = 0;
        IEnumerable<string> Source() { enumerated++; yield return "1a"; enumerated++; yield return "2"; }
        var query = Model.Query<User>(db).WhereIntegerInRaw("id", Source()); var clone = query.ToBase();
        Assert.Equal(2, enumerated); Assert.Equal(2, query.Get().Count); Assert.Equal(2, clone.Get(db).Count); Assert.Equal(2, enumerated);
    }
    [Fact]
    public void IntegerSnapshotsAndValidationDoNotMutateExistingPredicates()
    {
        using var db = Database(); var values = new List<string> { "1a" };
        var query = new SqliteQueryBuilder("users").WhereIntegerInRaw("id", values); var clone = query.Clone(); values.Add("3");
        Assert.Equal(1L, Assert.Single(query.Get(db))["id"]); Assert.Equal(1L, Assert.Single(clone.Get(db))["id"]);
        var sql = query.ToSql(); Assert.Throws<ArgumentException>(() => query.WhereIntegerInRaw("id", new object[] { new object() })); Assert.Equal(sql, query.ToSql());
        var cyclic = new List<object?>(); cyclic.Add(cyclic);
        Assert.Throws<ArgumentException>(() => query.WhereIntegerInRaw("id", cyclic)); Assert.Equal(sql, query.ToSql());
    }
}
