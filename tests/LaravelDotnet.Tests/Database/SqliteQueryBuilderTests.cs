using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public class SqliteQueryBuilderTests
{
    [Theory]
    [InlineData("users", "*", "select * from \"users\"")]
    [InlineData("public.users", "*", "select * from \"public\".\"users\"")]
    [InlineData("some\"table", "*", "select * from \"some\"\"table\"")]
    [InlineData("baz", "x.y as foo.bar", "select \"x\".\"y\" as \"foo.bar\" from \"baz\"")]
    [InlineData("baz", "w x.y.z as foo.bar", "select \"w x\".\"y\".\"z\" as \"foo.bar\" from \"baz\"")]
    public void CompilesLaravelProjections(string table, string column, string expected)
    {
        Assert.Equal(expected, new SqliteQueryBuilder(table).Select(column).ToSql());
    }

    [Fact]
    public void SelectsDistinctRowsOnTheSuppliedConnection()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(foo, bar); insert into users values (1, 2), (1, 2)";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").Distinct().Select("foo", "bar");
        Assert.Equal("select distinct \"foo\", \"bar\" from \"users\"", query.ToSql());
        using var command = query.CreateCommand(db);
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal(1, reader.GetInt32(0));
        Assert.Equal(2, reader.GetInt32(1));
        Assert.False(reader.Read());
    }
}
