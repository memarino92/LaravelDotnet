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
public sealed class ScalarSubqueryTests
{
    private class Post : Model
    {
        public override string Table => "posts";
        public override bool Timestamps => false;
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using var command = db.CreateCommand(); command.CommandText = "create table posts (id integer primary key, title text); insert into posts values (1,'Foo Post'),(2,'Bar Post')"; command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "scalar-subqueries.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void ScalarSqlBindingsAndRowsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var db = Database(); var models = Model.Query<Post>(db);
        var model = row.GetProperty("kind").GetString() == "model";
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("posts");
        var or = row.GetProperty("or").GetBoolean(); query.Where("id", or ? -1 : 1);
        var comparison = row.GetProperty("operator").GetString()!; var value = row.GetProperty("value").GetString()!;
        var source = new SqliteQueryBuilder().SelectRaw("?", "Sub query value");
        object? right = value;
        switch (row.GetProperty("shape").GetString())
        {
            case "callback":
                if (or) query.OrWhere(q => q.SelectRaw("?", "Sub query value"), comparison, value);
                else query.Where(q => q.SelectRaw("?", "Sub query value"), comparison, value);
                break;
            case "right-callback":
                if (or) query.OrWhereSubquery("title", comparison, q => q.SelectRaw("?", value));
                else query.WhereSubquery("title", comparison, q => q.SelectRaw("?", value));
                break;
            case "expression":
                if (or) query.OrWhere(new SqlExpression("'Sub query value'"), comparison, value);
                else query.Where(new SqlExpression("'Sub query value'"), comparison, value);
                break;
            case "right":
                if (or) query.OrWhere(new SqlExpression("'" + value + "'"), comparison, source);
                else query.Where(new SqlExpression("'" + value + "'"), comparison, source);
                break;
            default:
                if (row.GetProperty("shape").GetString() == "both") right = new SqliteQueryBuilder().SelectRaw("?", value);
                if (or) query.OrWhere(source, comparison, right); else query.Where(source, comparison, right);
                break;
        }
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value);
        var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        var ids = model ? models.OrderBy("id").Get().Select(p => Convert.ToInt64(p.GetAttribute("id"))) : query.OrderBy("id").Get(db).Select(p => Convert.ToInt64(p["id"]));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(v => v.GetInt64()), ids);
    }
    [Fact]
    public void TablelessSourcesSnapshotAndCloneWithoutChangingNullPredicates()
    {
        using var db = Database();
        var source = new SqliteQueryBuilder().SelectRaw("?", "Foo Post");
        var query = new SqliteQueryBuilder("posts").Where("title", source);
        var clone = query.Clone(); source.SelectRaw("'changed'");
        Assert.Equal(1L, Assert.Single(query.Get(db))["id"]);
        Assert.Equal(1L, Assert.Single(clone.Get(db))["id"]);
        Assert.Empty(new SqliteQueryBuilder("posts").Where("title", null).Get(db));
        Assert.Equal("select * from \"posts\"", new SqliteQueryBuilder("posts").Select().ToSql());
        var scalar = new SqliteQueryBuilder().SelectRaw("? as value", 42).Clone().Where(q => q.Where(new SqlExpression("1"), 1));
        Assert.Equal(42L, Assert.Single(scalar.Get(db))["value"]);
        Assert.Equal(42L, Assert.Single(scalar.Cursor(db))["value"]);
    }
    [Fact]
    public void ModelSourcesOnBothSidesApplyPredicatesAndSnapshot()
    {
        using var db = Database();
        var source = Model.Query<Post>(db).Where("id", 1);
        source.QueryBuilder.Select("title");
        var lhs = Model.Query<Post>(db).Where(source, "Foo Post");
        var rhs = Model.Query<Post>(db).Where("title", source);
        source.Where("id", 2);
        Assert.Equal(2, lhs.Get().Count);
        Assert.Single(rhs.Get());
        Assert.Single(Model.Query<Post>(db).WhereSubquery("id", q => q.SelectRaw("1")).Get());
    }
}
