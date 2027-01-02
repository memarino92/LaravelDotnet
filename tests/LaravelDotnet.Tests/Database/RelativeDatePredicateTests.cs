using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class RelativeDatePredicateTests
{
    private sealed class Record : Model { public override string Table => "periods"; public override bool Timestamps => false; }
    private sealed class Clock(DateTimeOffset value) : TimeProvider
    {
        public DateTimeOffset Value { get; set; } = value;
        public int Reads { get; private set; }
        public override DateTimeOffset GetUtcNow() { Reads++; return Value; }
    }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table periods (id integer primary key, a text, b text); insert into periods values (1,'2000-01-01 23:59:59','2000-01-02 00:00:00'),(2,'2000-01-02 12:34:56','2000-01-02 12:34:57'),(3,'2000-01-02 00:00:00','2000-01-03 00:00:00'),(4,'2000-01-03 00:00:00','2000-01-01 00:00:00'),(5,null,'2000-01-02 18:00:00'),(6,'2000-01-02 12:34:56.000000',null)"; command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "relative-date-predicates.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void RelativeDateBoundariesAndBindingsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var inner = Database(); using var db = new CountingDbConnection(inner);
        var model = row.GetProperty("kind").GetString() == "model"; var models = Model.Query<Record>(db);
        var query = model ? models.QueryBuilder : new SqliteQueryBuilder("periods"); if (row.GetProperty("baseline").GetBoolean()) query.Where("id", 0);
        var clock = new Clock(DateTimeOffset.Parse(row.GetProperty("now").GetString()!, CultureInfo.InvariantCulture));
        var value = row.GetProperty("columns"); var scalar = value.ValueKind == JsonValueKind.String;
        var parameters = new[] { scalar ? typeof(string) : typeof(IEnumerable<string>), typeof(TimeProvider) };
        object columns = scalar ? value.GetString()! : value.EnumerateArray().Select(column => column.GetString()!).ToArray();
        object target = model ? models : query;
        var method = target.GetType().GetMethod(row.GetProperty("method").GetString()!, parameters)!;
        var same = ReferenceEquals(target, method.Invoke(target, [columns, clock]));
        Assert.Equal(1, clock.Reads);
        using var command = query.CreateCommand(db); var bindings = command.Parameters.Cast<System.Data.Common.DbParameter>().Select(parameter => parameter.Value).ToArray(); var before = db.ReaderCount;
        var ids = model ? models.OrderBy("id").Get().Select(item => item["id"]).ToArray() : query.OrderBy("id").Get(db).Select(item => item["id"]).ToArray();
        var actual = new { same, bindings, before, ids, queries = db.ReaderCount };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("expected").GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + row.GetProperty("expected") + " Actual: " + JsonSerializer.Serialize(actual));
        Assert.Equal(1, clock.Reads); Assert.Equal(0, db.ScalarCount);
    }
    [Fact]
    public void RelativePredicatesSnapshotOneUtcClockReadingAndCloneFixedValues()
    {
        using var db = Database(); var clock = new Clock(new DateTimeOffset(2000, 1, 2, 12, 34, 56, TimeSpan.Zero));
        var query = new SqliteQueryBuilder("periods"); Assert.Same(query, query.WherePast(new[] { "a", "b" }, clock));
        Assert.Equal(1, clock.Reads); clock.Value = clock.Value.AddYears(10);
        using var original = query.CreateCommand(db); using var cloned = query.Clone().CreateCommand(db);
        Assert.All(original.Parameters.Cast<System.Data.Common.DbParameter>(), parameter => Assert.Equal("2000-01-02 12:34:56", parameter.Value));
        Assert.Equal(original.Parameters.Cast<System.Data.Common.DbParameter>().Select(parameter => parameter.Value), cloned.Parameters.Cast<System.Data.Common.DbParameter>().Select(parameter => parameter.Value)); Assert.Equal(1, clock.Reads);
    }
    [Fact]
    public void EmptyColumnListsRetainTheQueryWithoutAddingBindings()
    {
        using var db = Database(); var clock = new Clock(DateTimeOffset.UnixEpoch); var query = Model.Query<Record>(db);
        Assert.Same(query, query.WhereToday(Array.Empty<string>(), clock)); Assert.Equal(1, clock.Reads);
        using var command = query.QueryBuilder.CreateCommand(db); Assert.Empty(command.Parameters.Cast<System.Data.Common.DbParameter>());
        Assert.Equal(6, query.Get().Count); Assert.Equal(1, clock.Reads);
    }
}
