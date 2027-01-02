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
public sealed class ExpressionColumnTests
{
    private sealed class CustomExpression(string sql) : ISqlExpression { public string Sql => sql; }
    private sealed class MutableExpression(string sql) : ISqlExpression { public string Sql { get; set; } = sql; }
    private class Measure : Model { public override string Table => "measures"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table measures (id integer primary key, category text, score integer, baseline integer, optional integer); insert into measures values (1,'A',1,1,null),(2,'A',3,2,5),(3,'B',null,0,null),(4,'C',5,7,null),(5,'C',null,null,null)";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "expression-columns.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static void Apply(SqliteQueryBuilder query, string operation, bool or, bool not, Func<string, ISqlExpression> make)
    {
        if (operation.StartsWith("where-", StringComparison.Ordinal))
        {
            query.Where("id", or ? "=" : ">", or ? 2 : 0);
            switch (operation)
            {
                case "where-column": if (or) query.OrWhereColumn(make("score + 1"), not ? "!=" : ">", "baseline"); else query.WhereColumn(make("score + 1"), not ? "!=" : ">", "baseline"); break;
                case "where-column-short": if (or) query.OrWhereColumn("score", make("baseline")); else query.WhereColumn("score", make("baseline")); break;
                case "where-between":
                    if (or) { if (not) query.OrWhereNotBetween(make("score + 1"), 1, 5); else query.OrWhereBetween(make("score + 1"), 1, 5); }
                    else { if (not) query.WhereNotBetween(make("score + 1"), 1, 5); else query.WhereBetween(make("score + 1"), 1, 5); }
                    break;
                case "where-null":
                    if (or) { if (not) query.OrWhereNotNull(make("nullif(score, 3)")); else query.OrWhereNull(make("nullif(score, 3)")); }
                    else { if (not) query.WhereNotNull(make("nullif(score, 3)")); else query.WhereNull(make("nullif(score, 3)")); }
                    break;
                default:
                    ISqlExpression[] columns = [make("nullif(score, 3)"), make("optional")];
                    if (or) { if (not) query.OrWhereNotNull(columns); else query.OrWhereNull(columns); }
                    else { if (not) query.WhereNotNull(columns); else query.WhereNull(columns); }
                    break;
            }
            return;
        }
        query.Select("category").SelectRaw("sum(score) as total").SelectRaw("count(*) as count").Where("id", ">", 0);
        if (operation == "group" && not) query.GroupBy(new[] { make("category || ''"), make("length(category)") }); else query.GroupBy(make("category || ''"));
        if (operation == "group") return;
        query.Having("count", or ? "=" : ">", or ? 99 : 0);
        switch (operation)
        {
            case "having": if (or) query.OrHaving(make("sum(score)"), not ? "!=" : ">=", 3); else query.Having(make("sum(score)"), not ? "!=" : ">=", 3); break;
            case "having-short": if (or) query.OrHaving(make("sum(score)"), 4); else query.Having(make("sum(score)"), 4); break;
            case "having-null":
                if (or) { if (not) query.OrHavingNotNull(make("sum(score)")); else query.OrHavingNull(make("sum(score)")); }
                else { if (not) query.HavingNotNull(make("sum(score)")); else query.HavingNull(make("sum(score)")); }
                break;
            default:
                if (or) { if (not) query.OrHavingNotBetween(make("sum(score)"), 2, 4); else query.OrHavingBetween(make("sum(score)"), 2, 4); }
                else { if (not) query.HavingNotBetween(make("sum(score)"), 2, 4); else query.HavingBetween(make("sum(score)"), 2, 4); }
                break;
        }
    }
    private static void Apply(ModelQuery<Measure> query, string operation, bool or, bool not, Func<string, ISqlExpression> make)
    {
        if (operation.StartsWith("where-", StringComparison.Ordinal))
        {
            query.Where("id", or ? "=" : ">", or ? 2 : 0);
            switch (operation)
            {
                case "where-column": if (or) query.OrWhereColumn(make("score + 1"), not ? "!=" : ">", "baseline"); else query.WhereColumn(make("score + 1"), not ? "!=" : ">", "baseline"); break;
                case "where-column-short": if (or) query.OrWhereColumn("score", make("baseline")); else query.WhereColumn("score", make("baseline")); break;
                case "where-between":
                    if (or) { if (not) query.OrWhereNotBetween(make("score + 1"), 1, 5); else query.OrWhereBetween(make("score + 1"), 1, 5); }
                    else { if (not) query.WhereNotBetween(make("score + 1"), 1, 5); else query.WhereBetween(make("score + 1"), 1, 5); }
                    break;
                case "where-null":
                    if (or) { if (not) query.OrWhereNotNull(make("nullif(score, 3)")); else query.OrWhereNull(make("nullif(score, 3)")); }
                    else { if (not) query.WhereNotNull(make("nullif(score, 3)")); else query.WhereNull(make("nullif(score, 3)")); }
                    break;
                default:
                    ISqlExpression[] columns = [make("nullif(score, 3)"), make("optional")];
                    if (or) { if (not) query.OrWhereNotNull(columns); else query.OrWhereNull(columns); }
                    else { if (not) query.WhereNotNull(columns); else query.WhereNull(columns); }
                    break;
            }
            return;
        }
        query.Select("category").SelectRaw("sum(score) as total").SelectRaw("count(*) as count").Where("id", ">", 0);
        if (operation == "group" && not) query.GroupBy(new[] { make("category || ''"), make("length(category)") }); else query.GroupBy(make("category || ''"));
        if (operation == "group") return;
        query.Having("count", or ? "=" : ">", or ? 99 : 0);
        switch (operation)
        {
            case "having": if (or) query.OrHaving(make("sum(score)"), not ? "!=" : ">=", 3); else query.Having(make("sum(score)"), not ? "!=" : ">=", 3); break;
            case "having-short": if (or) query.OrHaving(make("sum(score)"), 4); else query.Having(make("sum(score)"), 4); break;
            case "having-null":
                if (or) { if (not) query.OrHavingNotNull(make("sum(score)")); else query.OrHavingNull(make("sum(score)")); }
                else { if (not) query.HavingNotNull(make("sum(score)")); else query.HavingNull(make("sum(score)")); }
                break;
            default:
                if (or) { if (not) query.OrHavingNotBetween(make("sum(score)"), 2, 4); else query.OrHavingBetween(make("sum(score)"), 2, 4); }
                else { if (not) query.HavingNotBetween(make("sum(score)"), 2, 4); else query.HavingBetween(make("sum(score)"), 2, 4); }
                break;
        }
    }
    [Theory, MemberData(nameof(Cases))]
    public void ExpressionColumnsMatchNativeSqlBindingsAndRows(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<Measure>(db);
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("measures");
        Func<string, ISqlExpression> make = row.GetProperty("expressionKind").GetString() switch { "builtin" => sql => new SqlExpression(sql), "condition" => sql => new SqlConditionExpression(sql), _ => sql => new CustomExpression(sql) };
        var operation = row.GetProperty("operation").GetString()!; var or = row.GetProperty("or").GetBoolean(); var not = row.GetProperty("not").GetBoolean();
        if (model) Apply(models, operation, or, not, make); else Apply(query, operation, or, not, make);
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value is DBNull ? null : p.Value); var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        query.OrderBy(operation.StartsWith("where-", StringComparison.Ordinal) ? "id" : "category");
        var items = model ? JsonSerializer.SerializeToNode(models.Get().Select(p => p.ToDictionary())) : JsonSerializer.SerializeToNode(query.Get(db));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), items));
    }
    [Fact]
    public void ExpressionListsValidateBeforeAppendingClausesAndCaptureSnapshots()
    {
        using var db = Database(); var query = new SqliteQueryBuilder("measures").Where("id", ">", 0); var sql = query.ToSql();
        ISqlExpression[] invalid = [new CustomExpression("optional"), new CustomExpression("")];
        Assert.Throws<ArgumentException>(() => query.WhereNull(invalid)); Assert.Equal(sql, query.ToSql());
        Assert.Throws<ArgumentException>(() => query.GroupBy(invalid)); Assert.Equal(sql, query.ToSql());
        Assert.Throws<ArgumentException>(() => query.WhereBetween(new CustomExpression(""), 1, 5)); Assert.Equal(sql, query.ToSql());
        using var command = query.CreateCommand(db); Assert.Single(command.Parameters.Cast<DbParameter>());
        var column = new MutableExpression("optional"); var captured = Model.Query<Measure>(db).WhereNull(column); var clone = captured.ToBase(); column.Sql = "score";
        Assert.Equal(4, captured.Get().Count); Assert.Equal(4, clone.Get(db).Count);
        Assert.Equal("select * from \"measures\"", new SqliteQueryBuilder("measures").WhereNull().GroupBy().ToSql());
    }
}
