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
public sealed class ModelJoinTests
{
    private class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private class Order : Model { public override string Table => "orders"; public override bool Timestamps => false; }
    private sealed class ActiveOrder : Order { public static void Boot() => AddGlobalScope<ActiveOrder>("active", q => q.Where("active", 1)); }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key, name text); create table orders (id integer primary key, user_id integer, total integer, active integer); insert into users values (1,'Alice'),(2,'Bob'),(3,'Carol'); insert into orders values (1,1,10,1),(2,1,30,0),(3,2,50,1),(4,99,70,1)";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "model-joins.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static void On(SqliteJoinClause join) => join.On("users.id", "=", "orders.user_id").Where("orders.active", 1);
    private static ModelQuery<User> Subquery(ModelQuery<User> query, SqliteQueryBuilder source, string shape, int minimum)
    {
        if (shape == "cross-sub") return query.CrossJoinSub(source, "orders");
        if (shape == "inner-sub")
        {
            if (minimum == 0) return query.JoinSub(source, "orders", On);
            if (minimum == 20) return query.JoinSub(source, "orders", "users.id", "orders.user_id");
            return query.JoinSub(source, "orders", "users.id", "=", "orders.user_id");
        }
        if (shape == "left-sub")
        {
            if (minimum == 0) return query.LeftJoinSub(source, "orders", On);
            if (minimum == 20) return query.LeftJoinSub(source, "orders", "users.id", "orders.user_id");
            return query.LeftJoinSub(source, "orders", "users.id", "=", "orders.user_id");
        }
        if (shape == "right-sub")
        {
            if (minimum == 0) return query.RightJoinSub(source, "orders", On);
            if (minimum == 20) return query.RightJoinSub(source, "orders", "users.id", "orders.user_id");
            return query.RightJoinSub(source, "orders", "users.id", "=", "orders.user_id");
        }
        throw new ArgumentException("Unknown subquery join shape.", nameof(shape));
    }
    private static ModelQuery<User> Subquery<TSource>(ModelQuery<User> query, ModelQuery<TSource> source, string shape, int minimum) where TSource : Model, new()
    {
        if (shape == "cross-sub") return query.CrossJoinSub(source, "orders");
        if (shape == "inner-sub")
        {
            if (minimum == 0) return query.JoinSub(source, "orders", On);
            if (minimum == 20) return query.JoinSub(source, "orders", "users.id", "orders.user_id");
            return query.JoinSub(source, "orders", "users.id", "=", "orders.user_id");
        }
        if (shape == "left-sub")
        {
            if (minimum == 0) return query.LeftJoinSub(source, "orders", On);
            if (minimum == 20) return query.LeftJoinSub(source, "orders", "users.id", "orders.user_id");
            return query.LeftJoinSub(source, "orders", "users.id", "=", "orders.user_id");
        }
        if (shape == "right-sub")
        {
            if (minimum == 0) return query.RightJoinSub(source, "orders", On);
            if (minimum == 20) return query.RightJoinSub(source, "orders", "users.id", "orders.user_id");
            return query.RightJoinSub(source, "orders", "users.id", "=", "orders.user_id");
        }
        throw new ArgumentException("Unknown subquery join shape.", nameof(shape));
    }
    private static ModelQuery<User> Table(ModelQuery<User> query, string shape, int minimum)
    {
        var active = minimum == 0 ? 1 : 0;
        return shape switch
        {
            "inner" => minimum == 20 ? query.Join("orders", "users.id", "orders.user_id") : query.Join("orders", "users.id", "=", "orders.user_id"),
            "left" => minimum == 20 ? query.LeftJoin("orders", "users.id", "orders.user_id") : query.LeftJoin("orders", "users.id", "=", "orders.user_id"),
            "right" => minimum == 20 ? query.RightJoin("orders", "users.id", "orders.user_id") : query.RightJoin("orders", "users.id", "=", "orders.user_id"),
            "cross" => query.CrossJoin("orders"),
            "inner-on" => query.Join("orders", On),
            "left-on" => query.LeftJoin("orders", On),
            "right-on" => query.RightJoin("orders", On),
            "cross-on" => query.CrossJoin("orders", On),
            "join-where" => query.JoinWhere("orders", "orders.active", "=", active),
            "left-where" => query.LeftJoinWhere("orders", "orders.active", "=", active),
            "right-where" => query.RightJoinWhere("orders", "orders.active", "=", active),
            _ => throw new ArgumentException("Unknown table join shape.", nameof(shape))
        };
    }
    [Theory, MemberData(nameof(Cases))]
    public void ModelJoinsMatchNativeSqlBindingsAttributesAndCounts(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var minimum = row.GetProperty("minimum").GetInt32(); var shape = row.GetProperty("shape").GetString()!;
        var query = Model.Query<User>(db).Select("users.id as user_id", "users.name", "orders.id as order_id", "orders.total").WhereRaw("? >= ?", minimum, 0);
        if (!shape.EndsWith("-sub", StringComparison.Ordinal)) Assert.Same(query, Table(query, shape, minimum));
        else switch (row.GetProperty("sourceKind").GetString())
        {
            case "model": Assert.Same(query, Subquery(query, Model.Query<Order>(db).Where("total", ">=", minimum), shape, minimum)); break;
            case "scoped": Assert.Same(query, Subquery(query, Model.Query<ActiveOrder>(db).Where("total", ">=", minimum), shape, minimum)); break;
            default: Assert.Same(query, Subquery(query, new SqliteQueryBuilder("orders").Where("total", ">=", minimum), shape, minimum)); break;
        }
        query.OrderBy("users.id").OrderBy("orders.id");
        using var command = query.QueryBuilder.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value); var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("items").GetRawText()), JsonSerializer.SerializeToNode(query.Get().Select(p => p.ToDictionary()))));
        Assert.Equal(row.GetProperty("count").GetInt64(), query.Count());
    }
    [Fact]
    public void ModelJoinSourcesSnapshotScopesAndColumnCrossJoinsRemainFluent()
    {
        using var db = Database(); var source = Model.Query<ActiveOrder>(db);
        var query = Model.Query<User>(db).Select("users.*").JoinSub(source, "orders", "users.id", "orders.user_id");
        source.Where("id", -1); var snapshot = query.ToBase();
        Assert.Equal(new object?[] { 1L, 2L }, query.OrderBy("users.id").Get().Select(p => p["id"]));
        Assert.Equal(2, snapshot.Get(db).Count);
        Assert.Equal(3, Model.Query<User>(db).Select("users.*").CrossJoin("orders", "users.id", "=", "orders.user_id").Get().Count);
    }
}
