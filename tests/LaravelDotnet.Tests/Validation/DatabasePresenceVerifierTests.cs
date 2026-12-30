using System.Data;
using System.Data.Common;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Validation;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationDatabasePresenceVerifierTest, exercised through real SQLite queries.
public sealed class DatabasePresenceVerifierTests
{
    [Fact]
    public void BasicCountAppliesNullNotNullEqualityBooleanAndNegatedConditions()
    {
        using var connection = Open();
        foreach (var update in new[] { "foo = 'present'", "bar = null", "baz = 'other'", "faz = 0", "\"not\" = 'admin'" })
        {
            Execute(connection, "insert into records(code,foo,bar,baz,faz,\"not\",closure) values ('value',null,'present','taylor',1,'member',1)");
            Execute(connection, "update records set " + update + " where id = last_insert_rowid()");
        }
        var verifier = new SqlitePresenceVerifier(connection);
        Assert.Equal(100, verifier.GetCount("records", "code", "value", extra: Extra()));
        Assert.Equal(105, verifier.GetCount("records", "code", "value"));
    }

    [Fact]
    public void ClosureConditionsAreGroupedWithTheBasePredicate()
    {
        using var connection = Open();
        Execute(connection, "insert into records(code,foo,bar,baz,faz,\"not\",closure) values ('other',null,'present','other',1,'member',0)");
        var conditions = Extra();
        conditions["0"] = (Action<SqliteQueryBuilder>)(query => query.Where("closure", 1).OrWhere("baz", "other"));
        Assert.Equal(100, new SqlitePresenceVerifier(connection).GetCount("records", "code", "value", extra: conditions));
        var groupOnly = new Dictionary<string, object?> { ["callback"] = (Action<SqliteQueryBuilder>)(query => query.Where("closure", 1).OrWhere("baz", "other")) };
        Assert.Equal(100, new SqlitePresenceVerifier(connection).GetCount("records", "code", "value", extra: groupOnly));
    }

    [Theory]
    [InlineData(null, "id", 100)]
    [InlineData(1, "id", 99)]
    [InlineData(1, null, 99)]
    [InlineData(1, "", 99)]
    [InlineData(1, "0", 99)]
    [InlineData("key-1", "uid", 99)]
    [InlineData("NULL", "uid", 100)]
    public void OptionalExcludedIdsUseTheConfiguredOrDefaultKey(object? exclude, string? idColumn, long expected)
    {
        using var connection = Open();
        Assert.Equal(expected, new SqlitePresenceVerifier(connection).GetCount("records", "code", "value", exclude, idColumn));
    }

    [Fact]
    public void NullSentinelIsCaseSensitive()
    {
        using var connection = Open();
        Execute(connection, "insert into records(code,uid) values ('lowercase','null')");
        var verifier = new SqlitePresenceVerifier(connection);
        Assert.Equal(0, verifier.GetCount("records", "code", "lowercase", "null", "uid"));
        Assert.Equal(1, verifier.GetCount("records", "code", "lowercase", "NULL", "uid"));
    }

    [Fact]
    public void IntegersAndBooleansArePreparedAsStringValuesAndMultiCountsAreDistinct()
    {
        using var connection = Open();
        Execute(connection, "insert into records(code) values ('0'),('1'),('7'),('7')");
        var verifier = new SqlitePresenceVerifier(connection);
        Assert.Equal(1, verifier.GetCount("records", "code", 0));
        Assert.Equal(1, verifier.GetCount("records", "code", false));
        Assert.Equal(1, verifier.GetCount("records", "code", true));
        Assert.Equal(4, verifier.GetMultiCount("records", "code", new object[] { false, true, 7, "value", 7 }));
        Assert.Equal(2, verifier.GetMultiCount("records", "code", new[] { 0, 1, 1 }));
        Assert.Equal(0, verifier.GetMultiCount("records", "code", Array.Empty<int>()));
    }

    [Theory]
    [InlineData("payload->number", 7)]
    [InlineData("payload->number", "7")]
    [InlineData("payload->boolean", true)]
    [InlineData("payload->boolean", "1")]
    [InlineData("payload->array[0]->name", "alpha")]
    [InlineData("payload->quoted'key", "quoted")]
    [InlineData("payload->dotted.key", "dot")]
    public void JsonPresenceComparisonsCastExtractedValuesToText(string column, object value)
    {
        using var connection = Open();
        var verifier = new SqlitePresenceVerifier(connection);
        Assert.Equal(100, verifier.GetCount("records", column, value));
        Assert.Equal(1, verifier.GetMultiCount("records", column, new[] { value, value }));
    }

    [Fact]
    public void JsonRootArraySelectorsAndExtraJsonConditionsAreSupported()
    {
        using var connection = Open();
        Execute(connection, "create table documents(payload text)");
        Execute(connection, "insert into documents values ('[\"first\",\"second\"]')");
        var verifier = new SqlitePresenceVerifier(connection);
        Assert.Equal(1, verifier.GetCount("documents", "payload->[0]", "first"));
        Assert.Equal(100, verifier.GetCount("records", "code", "value", extra: new Dictionary<string, object?> { ["payload->number"] = 7 }));
        Assert.Equal(0, verifier.GetCount("records", "code", "value", extra: new Dictionary<string, object?> { ["payload->number"] = "7" }));
    }

    [Fact]
    public void SingleNullLookupAndMultiNullCountsFollowSqlNullSemantics()
    {
        using var connection = Open(); var verifier = new SqlitePresenceVerifier(connection);
        Assert.Equal(100, verifier.GetCount("records", "foo", null));
        Assert.Equal(0, verifier.GetMultiCount("records", "foo", new object?[] { null }));
        Assert.Equal(100, verifier.GetCount("records", "payload->nil", null));
    }

    [Fact]
    public void ValuesAndJsonPathsCannotEscapeTheirSqlBindingsOrLiterals()
    {
        using var connection = Open(); var verifier = new SqlitePresenceVerifier(connection);
        Assert.Equal(0, verifier.GetCount("records", "code", "value' or 1=1 --"));
        Assert.Equal(0, verifier.GetCount("records", "payload->x'); drop table records; --", "anything"));
        Assert.Equal(100, verifier.GetCount("records", "code", "value"));
    }

    [Fact]
    public void ConnectionSelectionIsPerCallAndConnectionsRemainCallerOwned()
    {
        using var write = Open(); using var other = Open(); Execute(other, "delete from records");
        var names = new List<string?>();
        var verifier = new SqlitePresenceVerifier(name => { names.Add(name); return name == "other" ? other : write; });
        Assert.Equal(100, verifier.GetCount("records", "code", "value", connectionName: "write"));
        Assert.Equal(0, verifier.GetCount("records", "code", "value", connectionName: "other"));
        Assert.Equal(1, verifier.GetMultiCount("records", "code", new[] { "value" }));
        Assert.Equal(new string?[] { "write", "other", null }, names);
        Assert.Equal(ConnectionState.Open, write.State); Assert.Equal(ConnectionState.Open, other.State);
    }

    [Fact]
    public void CountsUseTheCallerTransaction()
    {
        using var connection = Open(); using var transaction = connection.BeginTransaction();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction; command.CommandText = "insert into records(code) values ('transactional')"; command.ExecuteNonQuery();
        }
        var verifier = new SqlitePresenceVerifier(connection, transaction);
        Assert.Equal(1, verifier.GetCount("records", "code", "transactional"));
        Assert.Equal(1, verifier.GetMultiCount("records", "code", new[] { "transactional" }));
        transaction.Rollback();
        Assert.Equal(0, new SqlitePresenceVerifier(connection).GetCount("records", "code", "transactional"));
    }

    [Fact]
    public void InvalidSourcesAndNestedMembershipValuesFailExplicitly()
    {
        using var connection = Open(); var verifier = new SqlitePresenceVerifier(connection);
        Assert.Throws<SqliteException>(() => verifier.GetCount("missing", "code", "value"));
        Assert.Throws<InvalidOperationException>(() => verifier.GetCount("records", "code", "value", connectionName: "named"));
        Assert.Throws<ArgumentException>(() => verifier.GetMultiCount("records", "code", new object[] { new[] { 1, 2 } }));
    }

    private static Dictionary<string, object?> Extra() => new()
    { ["foo"] = "NULL", ["bar"] = "NOT_NULL", ["baz"] = "taylor", ["faz"] = true, ["not"] = "!admin" };

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        Execute(connection, "create table records(id integer primary key, uid text, code text, foo text, bar text, baz text, faz integer, \"not\" text, closure integer, payload text)");
        using var command = connection.CreateCommand();
        command.CommandText = """
            with recursive numbers(n) as (values(1) union all select n+1 from numbers where n < 100)
            insert into records(id,uid,code,foo,bar,baz,faz,"not",closure,payload)
            select n, 'key-' || n, 'value', null, 'present', 'taylor', 1, 'member', 1, @payload from numbers
            """;
        command.Parameters.AddWithValue("@payload", JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["number"] = 7, ["boolean"] = true, ["nil"] = null,
            ["array"] = new[] { new { name = "alpha" } }, ["quoted'key"] = "quoted", ["dotted.key"] = "dot"
        }));
        command.ExecuteNonQuery(); return connection;
    }

    private static void Execute(DbConnection connection, string sql)
    { using var command = connection.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
}
