using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class SimplePaginationTests
{
    private class User : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class SmallUser : User { public override int PerPage => 1; }
    private sealed class LimitedUser : User
    {
        public static void Boot() => AddGlobalScope<LimitedUser>("limit", query => query.Limit(1));
    }
    private static (string Json, string Sql, IReadOnlyDictionary<string, object?> Options) Models<T>(CountingDbConnection db, string? kind, int maximum, int size, int page, string name) where T : Model, new()
    {
        var query = Model.Query<T>(db); if (kind == "all") query.WithTrashed(); if (kind == "deleted") query.OnlyTrashed();
        query.QueryBuilder.Where("id", "<=", maximum).OrderBy("id").Select("id", "email"); var result = query.SimplePaginate(size, page, name);
        return (result.ToJson(), query.QueryBuilder.ToSql(), result.Options);
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-simple-pagination.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    internal static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var setup = db.CreateCommand();
        setup.CommandText = "create table users (id integer primary key, email text, deleted_at text); insert into users values (1, 'taylorotwell@gmail.com', '2000-01-01 00:00:00'), (2, 'abigailotwell@gmail.com', null), (3, 'user3@example.com', null), (4, 'user4@example.com', '2000-01-01 00:00:00'), (5, 'user5@example.com', null), (6, 'user6@example.com', null)";
        setup.ExecuteNonQuery(); return db;
    }
    [Theory, MemberData(nameof(Cases))]
    public void QueryPagesMatchPinnedScopeSqlAndLookAheadWithoutCounting(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var inner = Database(); using var db = new CountingDbConnection(inner);
        var maximum = row.GetProperty("maximum").GetInt32(); var size = row.GetProperty("perPage").GetInt32(); var page = row.GetProperty("page").GetInt32(); var name = row.GetProperty("name").GetString()!;
        string json; string sql; IReadOnlyDictionary<string, object?> options;
        if (row.GetProperty("kind").GetString() == "raw")
        {
            var query = new SqliteQueryBuilder("users").Where("id", "<=", maximum).OrderBy("id").Select("id", "email");
            var result = query.SimplePaginate(db, size, page, name); json = result.ToJson(); sql = query.ToSql(); options = result.Options;
        }
        else
        {
            var kind = row.GetProperty("kind").GetString();
            (json, sql, options) = kind == "small" ? Models<SmallUser>(db, kind, maximum, size, page, name) : kind == "limited" ? Models<LimitedUser>(db, kind, maximum, size, page, name) : Models<User>(db, kind, maximum, size, page, name);
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("array").GetRawText()), JsonNode.Parse(json)), "Expected: " + row.GetProperty("array").GetRawText() + " Actual: " + json);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("options").GetRawText()), JsonSerializer.SerializeToNode(options)));
        // Existing adapters use named parameters, omit redundant base-table qualification,
        // and parenthesize existing filters before appending the soft-delete scope.
        var expectedSql = row.GetProperty("sql").GetString()!.Replace("\"users\".\"deleted_at\"", "\"deleted_at\"", StringComparison.Ordinal);
        var actualSql = System.Text.RegularExpressions.Regex.Replace(sql, "@p[0-9]+", "?").Replace("(\"id\" <= ?)", "\"id\" <= ?", StringComparison.Ordinal);
        Assert.Equal(expectedSql, actualSql);
        Assert.Equal(row.GetProperty("queries").GetInt32(), db.ReaderCount); Assert.Equal(0, db.ScalarCount);
    }
    [Fact]
    public void SimplePagesUseCallerTransactionsAndReplaceExistingLimits()
    {
        using var db = Database(); using var transaction = db.BeginTransaction(); using var insert = db.CreateCommand(); insert.Transaction = transaction;
        insert.CommandText = "insert into users values (7, 'transaction@example.com', null)"; insert.ExecuteNonQuery();
        var raw = new SqliteQueryBuilder("users").OrderBy("id").Offset(999).Limit(1).SimplePaginate(db, 2, 4, transaction: transaction);
        Assert.Single(raw); Assert.Equal(7L, raw[0]["id"]); Assert.False(raw.HasMorePages);
        var models = Model.Query<User>(db, transaction).OrderBy("id").Offset(999).Limit(1).SimplePaginate(2, 3);
        Assert.Single(models); Assert.Equal(7L, models[0]["id"]); transaction.Rollback();
        Assert.Empty(new SqliteQueryBuilder("users").OrderBy("id").SimplePaginate(db, 2, 4));
    }
    [Fact]
    public void LookAheadArithmeticDoesNotOverflowAtIntegerLimits()
    {
        using var db = Database(); var query = new SqliteQueryBuilder("users").OrderBy("id");
        var page = query.SimplePaginate(db, int.MaxValue, int.MaxValue); Assert.Empty(page); Assert.False(page.HasMorePages);
        Assert.Contains("limit 2147483648", query.ToSql()); Assert.Contains("offset 4611686011984936962", query.ToSql());
    }
}

[CollectionDefinition("Model pagination", DisableParallelization = true)]
public sealed class ModelPaginationCollection;
