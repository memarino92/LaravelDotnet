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
public sealed class ExistenceSubqueryTests
{
    private class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private class Order : Model { public override string Table => "orders"; public override bool Timestamps => false; }
    private sealed class ActiveOrder : Order { public static void Boot() => AddGlobalScope<ActiveOrder>("active", q => q.Where("active", 1)); }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key); create table orders (id integer primary key, user_id integer, active integer); insert into users values (1),(2),(3),(4); insert into orders values (1,1,1),(2,1,0),(3,2,0),(4,3,1)";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "existence-subqueries.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static void Configure(SqliteQueryBuilder source, string shape, int minimum)
    {
        if (shape == "nested") source.FromSub(new SqliteQueryBuilder("orders").Where("id", ">", minimum), "orders"); else source.From("orders");
        source.WhereColumn("orders.user_id", "users.id").Where("orders.id", ">", minimum);
        if (shape == "empty") source.Where("orders.id", -1);
        else if (shape == "union") source.UnionAll(new SqliteQueryBuilder("orders").Where("id", 2).WhereColumn("orders.user_id", "users.id"));
    }
    [Theory, MemberData(nameof(Cases))]
    public void ExistenceSqlBindingsAndRowsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<User>(db);
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("users"); var method = row.GetProperty("method").GetString()!; var minimum = row.GetProperty("minimum").GetInt32();
        query.Where("users.id", ">", method.StartsWith("or", StringComparison.Ordinal) ? 3 : minimum);
        var shape = row.GetProperty("shape").GetString()!; Action<SqliteQueryBuilder> configure = q => Configure(q, shape, minimum);
        switch (row.GetProperty("sourceKind").GetString())
        {
            case "scoped": ApplyModelSource(Model.Query<ActiveOrder>(db)); break;
            case "model": ApplyModelSource(Model.Query<Order>(db)); break;
            case "callback":
                if (model) switch (method)
                {
                    case "whereExists": models.WhereExists(configure); break;
                    case "whereNotExists": models.WhereNotExists(configure); break;
                    case "orWhereExists": models.OrWhereExists(configure); break;
                    default: models.OrWhereNotExists(configure); break;
                }
                else switch (method)
                {
                    case "whereExists": query.WhereExists(configure); break;
                    case "whereNotExists": query.WhereNotExists(configure); break;
                    case "orWhereExists": query.OrWhereExists(configure); break;
                    default: query.OrWhereNotExists(configure); break;
                }
                break;
            default:
                var source = new SqliteQueryBuilder(); configure(source);
                if (model) switch (method)
                {
                    case "whereExists": models.WhereExists(source); break;
                    case "whereNotExists": models.WhereNotExists(source); break;
                    case "orWhereExists": models.OrWhereExists(source); break;
                    default: models.OrWhereNotExists(source); break;
                }
                else Add(query, method, source);
                break;
        }
        using var command = query.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value); var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        var ids = model ? models.OrderBy("users.id").Get().Select(p => Convert.ToInt64(p["id"])) : query.OrderBy("users.id").Get(db).Select(p => Convert.ToInt64(p["id"]));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(v => v.GetInt64()), ids);

        void ApplyModelSource<TSource>(ModelQuery<TSource> source) where TSource : Model, new()
        {
            configure(source.QueryBuilder);
            if (model) switch (method)
            {
                case "whereExists": models.WhereExists(source); break;
                case "whereNotExists": models.WhereNotExists(source); break;
                case "orWhereExists": models.OrWhereExists(source); break;
                default: models.OrWhereNotExists(source); break;
            }
            else Add(query, method, source.ToBase());
        }
    }
    private static void Add(SqliteQueryBuilder query, string method, SqliteQueryBuilder source)
    {
        switch (method)
        {
            case "whereExists": query.WhereExists(source); break;
            case "whereNotExists": query.WhereNotExists(source); break;
            case "orWhereExists": query.OrWhereExists(source); break;
            default: query.OrWhereNotExists(source); break;
        }
    }
    [Fact]
    public void CallbackSourcesExecuteOnceAndSnapshotsRemainIndependent()
    {
        using var db = Database(); var calls = 0;
        var query = new SqliteQueryBuilder("users").WhereExists(q => { calls++; q.SelectRaw("1").WhereRaw("1 = ?", 1); });
        var clone = query.Clone(); Assert.Equal(1, calls); Assert.Equal(4, query.Get(db).Count); Assert.Equal(4, clone.Get(db).Count); Assert.Equal(1, calls);
        var source = Model.Query<ActiveOrder>(db); source.QueryBuilder.WhereColumn("orders.user_id", "users.id");
        var models = Model.Query<User>(db).WhereExists(source); source.Where("id", -1);
        Assert.Equal(new object?[] { 1L, 3L }, models.OrderBy("id").Get().Select(p => p["id"]));
        Assert.Equal(4, Model.Query<User>(db).WhereNotExists(q => q.SelectRaw("1").WhereRaw("1 = 0")).Get().Count);
    }
}
