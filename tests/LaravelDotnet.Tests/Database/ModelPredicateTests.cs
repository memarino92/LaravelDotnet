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
public sealed class ModelPredicateTests
{
    private class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key, age integer, name text, email text, min_age integer, max_age integer, deleted_at text); insert into users values (1,20,'one',null,18,30,null),(2,26,'Two','two@test',30,40,null),(3,30,'three','three@test',25,35,null),(4,40,'Other',null,0,50,'2020-01-01')";
        command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "model-predicates.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static ModelQuery<User> Apply(ModelQuery<User> query, string operation, bool or)
    {
        string[] columns = ["name", "email"];
        Action<SqliteQueryBuilder>[] callbacks = [q => q.Where("age", ">=", 26), q => q.Where("name", "like", "%o%")];
        ColumnComparison[] comparisons = [new("age", ">", "min_age"), new("age", "<=", "max_age")];
        ValueComparison[] values = [new("age", ">=", 26), new("name", "!=", "Other")];
        var dictionary = new Dictionary<string, object?> { ["age"] = 26, ["name"] = "Two" };
        Action<SqliteQueryBuilder> nested = q => q.Where("age", ">=", 26).OrWhere("name", "one");
        return operation switch
        {
            "basic" => or ? query.OrWhere("age", ">=", 26) : query.Where("age", ">=", 26),
            "not" => or ? query.OrWhereNot("age", ">=", 26) : query.WhereNot("age", ">=", 26),
            "null" => or ? query.OrWhereNull("email") : query.WhereNull("email"),
            "notnull" => or ? query.OrWhereNotNull("email") : query.WhereNotNull("email"),
            "multi-null" => or ? query.OrWhereNull("email", "deleted_at") : query.WhereNull("email", "deleted_at"),
            "like" => or ? query.OrWhereLike("name", "%o%") : query.WhereLike("name", "%o%"),
            "notlike" => or ? query.OrWhereNotLike("name", "%o%") : query.WhereNotLike("name", "%o%"),
            "column" => or ? query.OrWhereColumn("age", ">", "min_age") : query.WhereColumn("age", ">", "min_age"),
            "column-set" => or ? query.OrWhereColumn(comparisons) : query.WhereColumn(comparisons),
            "between" => or ? query.OrWhereBetween("age", 20, 30) : query.WhereBetween("age", 20, 30),
            "notbetween" => or ? query.OrWhereNotBetween("age", 20, 30) : query.WhereNotBetween("age", 20, 30),
            "between-columns" => or ? query.OrWhereBetweenColumns("age", "min_age", "max_age") : query.WhereBetweenColumns("age", "min_age", "max_age"),
            "notbetween-columns" => or ? query.OrWhereNotBetweenColumns("age", "min_age", "max_age") : query.WhereNotBetweenColumns("age", "min_age", "max_age"),
            "row" => or ? query.OrWhereRowValues(["id", "age"], ">", [1, 25]) : query.WhereRowValues(["id", "age"], ">", [1, 25]),
            "raw" => or ? query.OrWhereRaw("age >= ? and name != ?", 26, "Other") : query.WhereRaw("age >= ? and name != ?", 26, "Other"),
            "dictionary" => or ? query.OrWhere(dictionary) : query.Where(dictionary),
            "values" => or ? query.OrWhere(values) : query.Where(values),
            "nested" => or ? query.OrWhere(nested) : query.Where(nested),
            "all" => or ? query.OrWhereAll(columns, "like", "%o%") : query.WhereAll(columns, "like", "%o%"),
            "any" => or ? query.OrWhereAny(columns, "like", "%o%") : query.WhereAny(columns, "like", "%o%"),
            "none" => or ? query.OrWhereNone(columns, "like", "%o%") : query.WhereNone(columns, "like", "%o%"),
            "callback-all" => or ? query.OrWhereAll(callbacks) : query.WhereAll(callbacks),
            "callback-any" => or ? query.OrWhereAny(callbacks) : query.WhereAny(callbacks),
            "callback-none" => or ? query.OrWhereNone(callbacks) : query.WhereNone(callbacks),
            _ => throw new ArgumentException("Unknown native predicate scenario.", nameof(operation))
        };
    }
    [Theory, MemberData(nameof(Cases))]
    public void FluentPredicatesMatchNativeModelSqlBindingsAndRows(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var db = Database();
        var query = Model.Query<User>(db).Where("id", ">", row.GetProperty("minimum").GetInt32());
        Assert.Same(query, Apply(query, row.GetProperty("operation").GetString()!, row.GetProperty("or").GetBoolean()));
        using var command = query.QueryBuilder.CreateCommand(db);
        var parameters = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName, p => p.Value); var bindings = new List<object?>();
        var sql = Regex.Replace(command.CommandText, "@[A-Za-z_][A-Za-z0-9_]*", match => { bindings.Add(parameters[match.Value]); return "?"; });
        Assert.Equal(row.GetProperty("sql").GetString(), sql);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("bindings").GetRawText()), JsonSerializer.SerializeToNode(bindings)));
        Assert.Equal(row.GetProperty("ids").EnumerateArray().Select(v => v.GetInt64()), query.OrderBy("id").Get().Select(p => Convert.ToInt64(p["id"])));
    }
}
