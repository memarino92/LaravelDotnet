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
public sealed class SqliteBitwiseTests
{
    private class Flag : Model { public override string Table => "flags"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table flags (id integer primary key, category text, bits integer, mask integer); insert into flags values (1,'A',-1,1),(2,'A',0,2),(3,'B',1,3),(4,'B',2,1),(5,'C',3,2),(6,'C',8,64),(7,'D',null,1),(8,'E',-9223372036854775808,1),(9,'E',9223372036854775807,0)";
        command.ExecuteNonQuery(); return db;
    }
    private static IEnumerable<object[]> Data(string property)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqlite-bitwise.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty(property).EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    public static IEnumerable<object[]> Cases() => Data("cases");
    public static IEnumerable<object[]> Errors() => Data("errors");
    private static void Apply(SqliteQueryBuilder query, string clause, string comparison, bool or, bool expression, long mask)
    {
        if (clause == "having")
        {
            query.Select("category").SelectRaw("max(bits) as aggregate_bits").SelectRaw("count(*) as total").GroupBy("category").Having("total", or ? "=" : ">", or ? 99 : 0);
            object value = expression ? new SqlExpression(mask.ToString(CultureInfo.InvariantCulture)) : mask;
            if (or) query.OrHaving("aggregate_bits", comparison, value); else query.Having("aggregate_bits", comparison, value);
            return;
        }
        query.Where("id", or ? "=" : ">", or ? 2 : 0);
        if (clause == "where-column")
        {
            if (expression) { if (or) query.OrWhereColumn("bits", comparison, new SqlExpression("mask")); else query.WhereColumn("bits", comparison, new SqlExpression("mask")); }
            else { if (or) query.OrWhereColumn("bits", comparison, "mask"); else query.WhereColumn("bits", comparison, "mask"); }
            return;
        }
        object operand = expression ? new SqlExpression(mask.ToString(CultureInfo.InvariantCulture)) : mask;
        if (clause == "where-not") { if (or) query.OrWhereNot("bits", comparison, operand); else query.WhereNot("bits", comparison, operand); }
        else { if (or) query.OrWhere("bits", comparison, operand); else query.Where("bits", comparison, operand); }
    }
    private static void Apply(ModelQuery<Flag> query, string clause, string comparison, bool or, bool expression, long mask)
    {
        if (clause == "having")
        {
            query.Select("category").SelectRaw("max(bits) as aggregate_bits").SelectRaw("count(*) as total").GroupBy("category").Having("total", or ? "=" : ">", or ? 99 : 0);
            object value = expression ? new SqlExpression(mask.ToString(CultureInfo.InvariantCulture)) : mask;
            if (or) query.OrHaving("aggregate_bits", comparison, value); else query.Having("aggregate_bits", comparison, value);
            return;
        }
        query.Where("id", or ? "=" : ">", or ? 2 : 0);
        if (clause == "where-column")
        {
            if (expression) { if (or) query.OrWhereColumn("bits", comparison, new SqlExpression("mask")); else query.WhereColumn("bits", comparison, new SqlExpression("mask")); }
            else { if (or) query.OrWhereColumn("bits", comparison, "mask"); else query.WhereColumn("bits", comparison, "mask"); }
            return;
        }
        object operand = expression ? new SqlExpression(mask.ToString(CultureInfo.InvariantCulture)) : mask;
        if (clause == "where-not") { if (or) query.OrWhereNot("bits", comparison, operand); else query.WhereNot("bits", comparison, operand); }
        else { if (or) query.OrWhere("bits", comparison, operand); else query.Where("bits", comparison, operand); }
    }
    [Theory, MemberData(nameof(Cases))]
    public void BitwiseSqlBindingsAndRowsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<Flag>(db); var query = model ? models.QueryBuilder : new SqliteQueryBuilder("flags");
        var clause = row.GetProperty("clause").GetString()!; var comparison = row.GetProperty("operator").GetString()!; var or = row.GetProperty("or").GetBoolean(); var expression = row.GetProperty("rhs").GetString() == "expression";
        var value = row.GetProperty("mask"); var mask = value.ValueKind == JsonValueKind.Null ? 0 : value.GetInt64();
        if (model) Apply(models, clause, comparison, or, expression, mask); else Apply(query, clause, comparison, or, expression, mask);
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value is DBNull ? null : p.Value); var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        query.OrderBy(clause == "having" ? "category" : "id");
        var items = model ? JsonSerializer.SerializeToNode(models.Get().Select(p => p.ToDictionary())) : JsonSerializer.SerializeToNode(query.Get(db));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), items));
    }
    [Theory, MemberData(nameof(Errors))]
    public void NullOperandsRejectWithoutChangingTheQuery(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var models = Model.Query<Flag>(db).Where("id", 1); var model = row.GetProperty("kind").GetString() == "model"; var query = model ? models.QueryBuilder : new SqliteQueryBuilder("flags").Where("id", 1);
        var comparison = row.GetProperty("operator").GetString()!; var having = row.GetProperty("clause").GetString() == "having";
        var before = query.ToSql();
        var error = Assert.Throws<ArgumentException>(() => { if (model) { if (having) models.Having("bits", comparison, null); else models.Where("bits", comparison, null); } else { if (having) query.Having("bits", comparison, null); else query.Where("bits", comparison, null); } });
        Assert.StartsWith(row.GetProperty("message").GetString()!, error.Message); Assert.Equal(before, query.ToSql());
        Assert.Equal(row.GetProperty("before").GetString(), Regex.Replace(before, "@[A-Za-z_][A-Za-z0-9_]*", "?"));
        Assert.Equal(row.GetProperty("before").GetString(), row.GetProperty("after").GetString());
        using var command = query.CreateCommand(db); Assert.Single(command.Parameters.Cast<DbParameter>());
    }
    [Fact]
    public void InvalidDialectOperatorsAndExpressionNullOperandsRemainValidated()
    {
        using var db = Database();
        Assert.Throws<ArgumentException>(() => new SqliteQueryBuilder("flags").Where("bits", "^", 1));
        Assert.Throws<ArgumentException>(() => Model.Query<Flag>(db).Having(new SqlExpression("max(bits)"), "&", null));
        var ids = new SqliteQueryBuilder("flags").Where("bits", "&", new SqlExpression("null")).Get(db);
        Assert.Empty(ids);
    }
}
