using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseQueryBuilderTest::testSqliteInsertOrIgnoreReturningMethod* and validation cases.
public sealed class InsertOrIgnoreReturningTests
{
    [Fact]
    public void ReturningSelectsOnlyNewRowsAndMapsReorderedBatchColumns()
    {
        using var db = OpenDatabase();
        var query = new SqliteQueryBuilder("users");
        var first = Assert.Single(query.InsertOrIgnoreReturning(db, Row("first", "a"), returning: ["id", "email"]));
        Assert.Equal(1L, first["id"]);
        Assert.Equal("a", first["email"]);
        Assert.False(first.ContainsKey("name"));
        Assert.Empty(query.InsertOrIgnoreReturning(db, Row("first", "a")));
        var rows = query.InsertOrIgnoreReturning(db, new[]
        {
            Row("first", "a"), Row("second", "b"),
            new Dictionary<string, object?> { ["email"] = "c", ["name"] = "third" }
        }, returning: ["name", "email"]);
        Assert.Equal(new[] { "second", "third" }, rows.Select(row => (string)row["name"]!).Order());
        Assert.Contains(rows, row => Equals(row["name"], "third") && Equals(row["email"], "c"));
        Assert.Equal(3, query.Count(db));
    }

    [Fact]
    public void DefaultReturningIncludesDefaultsGeneratedValuesAndNulls()
    {
        using var db = OpenDatabase();
        var row = Assert.Single(new SqliteQueryBuilder("users").InsertOrIgnoreReturning(db, Row("First", null)));
        Assert.Equal(1L, row["id"]);
        Assert.Null(row["email"]);
        Assert.Equal(5L, row["votes"]);
        Assert.Equal("FIRST", row["label"]);
    }

    [Fact]
    public void NamedUniqueTargetSkipsThatConflictAndThrowsOnOtherUniqueConstraints()
    {
        using var db = OpenDatabase();
        var query = new SqliteQueryBuilder("users");
        Assert.Single(query.InsertOrIgnoreReturning(db, Row("first", "a"), uniqueBy: "email"));
        Assert.Empty(query.InsertOrIgnoreReturning(db, Row("other", "a"), uniqueBy: "email"));
        Assert.Throws<SqliteException>(() => query.InsertOrIgnoreReturning(db, Row("first", "b"), uniqueBy: "email"));
        Assert.Equal(1, query.Count(db));
    }

    [Fact]
    public void CompositeUniqueTargetIgnoresOnlyMatchingPairs()
    {
        using var db = OpenDatabase();
        var query = new SqliteQueryBuilder("contacts");
        Dictionary<string, object?> Contact(int tenant) => new() { ["tenant"] = tenant, ["email"] = "a" };
        Assert.Single(query.InsertOrIgnoreReturning(db, Contact(1), uniqueBy: ["tenant", "email"]));
        Assert.Empty(query.InsertOrIgnoreReturning(db, Contact(1), uniqueBy: ["tenant", "email"]));
        Assert.Single(query.InsertOrIgnoreReturning(db, Contact(2), uniqueBy: ["tenant", "email"]));
        Assert.Equal(2, query.Count(db));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ReturningDoesNotSwallowNotNullOrCheckFailures(string? name)
    {
        using var db = OpenDatabase();
        var query = new SqliteQueryBuilder("users");
        Assert.Throws<SqliteException>(() => query.InsertOrIgnoreReturning(db, Row(name, "a")));
        Assert.Equal(0, query.Count(db));
    }

    [Fact]
    public void EmptyInputsDoNotExecuteEvenWithUnusedInvalidColumnOptions()
    {
        using var db = new SqliteConnection(); // Closed: any SQL would fail.
        var query = new SqliteQueryBuilder("users");
        Assert.Empty(query.InsertOrIgnoreReturning(db, new Dictionary<string, object?>(), returning: [], uniqueBy: []));
        Assert.Empty(query.InsertOrIgnoreReturning(db, Array.Empty<IReadOnlyDictionary<string, object?>>(), returning: []));
    }

    [Fact]
    public void RejectsEmptyTargetsProjectionsAndMismatchedBatchShapes()
    {
        using var db = OpenDatabase();
        var query = new SqliteQueryBuilder("users");
        Assert.Throws<ArgumentException>(() => query.InsertOrIgnoreReturning(db, Row("a", "a"), uniqueBy: ""));
        Assert.Throws<ArgumentException>(() => query.InsertOrIgnoreReturning(db, Row("a", "a"), uniqueBy: []));
        Assert.Throws<ArgumentException>(() => query.InsertOrIgnoreReturning(db, Row("a", "a"), returning: []));
        Assert.Throws<ArgumentException>(() => query.InsertOrIgnoreReturning(db, new[]
        {
            Row("a", "a"), new Dictionary<string, object?> { ["name"] = "b", ["votes"] = 1 }
        }));
        Assert.Equal(0, query.Count(db));
    }

    [Fact]
    public void ReturningUsesTransactionAndIgnoresReadFiltersWithoutMutatingThem()
    {
        using var db = OpenDatabase();
        var query = new SqliteQueryBuilder("users").Where("id", 99).Limit(1);
        var sql = query.ToSql();
        using (var transaction = db.BeginTransaction())
        {
            var row = Assert.Single(query.InsertOrIgnoreReturning(db, Row("a", "a"), transaction: transaction));
            Assert.Equal(1L, row["id"]);
            Assert.Equal(1, new SqliteQueryBuilder("users").Count(db, transaction: transaction));
            transaction.Rollback();
        }
        Assert.Equal(sql, query.ToSql());
        Assert.Equal(0, new SqliteQueryBuilder("users").Count(db));
    }

    private static Dictionary<string, object?> Row(string? name, string? email) => new() { ["name"] = name, ["email"] = email };

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE CHECK(length(name)>0),
                email TEXT UNIQUE, votes INTEGER DEFAULT 5, label TEXT GENERATED ALWAYS AS (upper(name)) STORED);
            CREATE TABLE contacts (id INTEGER PRIMARY KEY, tenant INTEGER, email TEXT, UNIQUE(tenant,email));
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
