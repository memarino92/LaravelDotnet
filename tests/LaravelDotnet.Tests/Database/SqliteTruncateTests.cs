using System.Data.Common;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class SqliteTruncateTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; public override bool UsesSoftDeletes => true; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqlite-truncate.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private static SqliteConnection Database(string table)
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using var command = db.CreateCommand();
        command.CommandText = $"attach database ':memory:' as archive; create table {SqliteQueryBuilder.Wrap(table)} (id integer primary key autoincrement, name text)";
        command.ExecuteNonQuery(); new SqliteQueryBuilder(table).Insert(db, [new Dictionary<string, object?> { ["id"] = 10, ["name"] = "one" }, new Dictionary<string, object?> { ["id"] = 20, ["name"] = "two" }]);
        return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedSqliteTruncate(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        var table = row.GetProperty("table").GetString()!; using var inner = Database(table); using var db = new CountingDbConnection(inner);
        using var transaction = row.GetProperty("rollback").GetBoolean() ? db.BeginTransaction() : null;
        var calls = 0; var callback = row.GetProperty("callback").GetBoolean();
        var model = new ModelQuery<User>(db, transaction); var query = row.GetProperty("kind").GetString() == "model" ? model.QueryBuilder : new SqliteQueryBuilder();
        if (callback) query.BeforeQuery(q => { calls++; q.From(table); }); else query.From(table);
        query.Where("id", 999).OrderBy("id").Limit(1);
        var sql = new List<string>(); var bindings = new List<object?[]>();
        db.BeforeExecute = command => { sql.Add(command.CommandText.Replace("@name", "?")); bindings.Add(command.Parameters.Cast<DbParameter>().Select(p => p.Value is DBNull ? null : p.Value).ToArray()); };
        if (row.GetProperty("kind").GetString() == "model") model.Truncate(); else query.Truncate(db, transaction);
        db.BeforeExecute = null;
        Assert.Equal(row.GetProperty("sql").EnumerateArray().Select(s => s.GetString()), sql);
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("bindings")), JsonSerializer.Serialize(bindings));
        Assert.Equal(row.GetProperty("calls").GetInt32(), calls);
        Assert.Equal(row.GetProperty("empty").GetInt64(), new SqliteQueryBuilder(table).Count(db, transaction: transaction));
        var next = new SqliteQueryBuilder(table).InsertGetId(db, new Dictionary<string, object?> { ["name"] = "after" }, transaction: transaction);
        Assert.Equal(row.GetProperty("next").GetInt64(), next);
        transaction?.Rollback();
        Assert.Equal(JsonSerializer.Serialize(row.GetProperty("rows")), JsonSerializer.Serialize(new SqliteQueryBuilder(table).OrderBy("id").Get(db)));
    }
    [Theory]
    [InlineData("")]
    [InlineData("main.users.extra")]
    [InlineData("users as u")]
    [InlineData(".users")]
    public void RejectsInvalidSourcesBeforeExecutingStatements(string table)
    {
        using var inner = Database("users"); using var db = new CountingDbConnection(inner); var executed = 0;
        db.BeforeExecute = _ => executed++;
        var query = table.Length == 0 ? new SqliteQueryBuilder() : new SqliteQueryBuilder(table);
        var error = Record.Exception(() => query.Truncate(db));
        Assert.True(error is ArgumentException or InvalidOperationException);
        Assert.Equal(0, executed);
    }
    [Fact]
    public void MissingSequenceTableFailureLeavesRowsIntact()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key); insert into users values (1)"; command.ExecuteNonQuery();
        Assert.Throws<SqliteException>(() => new SqliteQueryBuilder("users").Truncate(db));
        Assert.Equal(1, new SqliteQueryBuilder("users").Count(db));
    }
}
