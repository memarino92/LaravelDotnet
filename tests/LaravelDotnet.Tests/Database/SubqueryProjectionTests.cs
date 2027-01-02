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
public sealed class SubqueryProjectionTests
{
    private class Post : Model { public override string Table => "posts"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table posts (id integer primary key, title text, content text); insert into posts values (1,'Foo Post','Lorem Ipsum.'),(2,'Bar Post','Different content.')"; command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "subquery-projections.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static void Configure(SqliteQueryBuilder source, string shape)
    {
        if (shape == "tableless") { source.Select("content"); return; }
        source.From("posts", "source");
        if (shape == "bound") source.SelectRaw("? || content", "prefix / 日本 ").Where("source.id", 1);
        else
        {
            source.Select("content").WhereColumn("source.id", "posts.id");
            if (shape == "union") source.UnionAll(new SqliteQueryBuilder().SelectRaw("?", "fallback")).Limit(1);
        }
    }
    [Theory, MemberData(nameof(Cases))]
    public void ProjectionSqlBindingsAndHydratedAttributesMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<Post>(db);
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("posts"); query.Where("posts.id", ">", row.GetProperty("minimum").GetInt32());
        var projection = row.GetProperty("projection").GetString();
        if (projection == "append") { if (model) models.Select("id").AddSelect("title"); else query.Select("id").AddSelect("title"); }
        var shape = row.GetProperty("shape").GetString()!; var sourceKind = row.GetProperty("sourceKind").GetString();
        if (sourceKind == "callback")
        {
            if (model) models.SelectSub(q => Configure(q, shape), "foo"); else query.SelectSub(q => Configure(q, shape), "foo");
        }
        else if (sourceKind == "model")
        {
            var source = Model.Query<Post>(db); Configure(source.QueryBuilder, shape);
            if (model) models.SelectSub(source, "foo"); else query.SelectSub(source.ToBase(), "foo");
        }
        else
        {
            var source = new SqliteQueryBuilder(); Configure(source, shape);
            if (model) models.SelectSub(source, "foo"); else query.SelectSub(source, "foo");
        }
        if (model) models.SelectExpression("1 + 1", "expr").SelectExpression(new SqlExpression("2 + 2"), "expr2");
        else query.SelectExpression("1 + 1", "expr").SelectExpression(new SqlExpression("2 + 2"), "expr2");
        if (projection == "replace") { if (model) models.Select("id", "title"); else query.Select("id", "title"); }
        query.OrderBy("posts.id");
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value);
        var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        var items = model ? JsonSerializer.SerializeToNode(models.Get().Select(p => p.ToDictionary())) : JsonSerializer.SerializeToNode(query.Get(db));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), items));
    }
    [Fact]
    public void ModelSelectionsResetBindingsAndPreserveIndependentProjectionSources()
    {
        using var db = Database();
        var source = Model.Query<Post>(db).SelectRaw("?", "original").Limit(1);
        var query = Model.Query<Post>(db).Select("id").SelectSub(source, "foo");
        var snapshot = query.ToBase(); source.Select("title");
        Assert.All(query.Get(), p => Assert.Equal("original", p["foo"]));
        Assert.All(snapshot.Get(db), p => Assert.Equal("original", p["foo"]));
        query.Select(); using var command = query.QueryBuilder.CreateCommand(db); Assert.Empty(command.Parameters.Cast<DbParameter>());
        Assert.Equal(3, query.Get()[0].ToDictionary().Count);
        Assert.Equal("select (1 + 1) as \"quote\"\"alias\" from \"posts\"", new SqliteQueryBuilder("posts").SelectExpression("1 + 1", "quote\"alias").ToSql());
    }
}
