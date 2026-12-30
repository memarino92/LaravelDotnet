using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class SqliteSchemaBuilderTests
{
    [Fact]
    public void InspectsTablesViewsAndColumnsCaseInsensitively()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "create table users(id integer primary key, name text, upper_name text generated always as (upper(name)) virtual); create view names as select name from users; attach ':memory:' as other; create table other.posts(id)";
        command.ExecuteNonQuery();
        var schema = new SqliteSchemaBuilder(db);
        Assert.True(schema.HasTable("USERS"));
        Assert.False(schema.HasTable("names"));
        Assert.True(schema.HasView("names"));
        Assert.False(schema.HasView("users"));
        Assert.True(schema.HasTable("other.posts"));
        Assert.Equal(new[] { "id", "name", "upper_name" }, schema.GetColumnListing("users"));
        Assert.True(schema.HasColumn("users", "NAME"));
        Assert.True(schema.HasColumns("users", ["id", "UPPER_NAME"]));
        Assert.False(schema.HasColumns("users", ["id", "missing"]));
        Assert.Empty(schema.GetColumnListing("missing"));
        Assert.False(schema.HasTable("users' or 1=1 --"));
    }
}
