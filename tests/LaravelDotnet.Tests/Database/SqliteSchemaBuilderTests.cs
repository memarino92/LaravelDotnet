using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class SqliteSchemaBuilderTests
{
    [Fact]
    public void ReportsColumnDefinitionsDefaultsAndGeneration()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "create table products(id integer primary key, name varchar(100) not null default 'untitled', price numeric(10,2), doubled numeric generated always as (price * 2) stored)";
        command.ExecuteNonQuery();
        var schema = new SqliteSchemaBuilder(db);
        var columns = schema.GetColumns("products");
        Assert.Equal(1, columns[0].PrimaryKeyPosition);
        Assert.False(columns[1].Nullable);
        Assert.Equal("'untitled'", columns[1].Default);
        Assert.True(columns[2].Nullable);
        Assert.Equal("stored", columns[3].Generation);
        Assert.Equal("varchar", schema.GetColumnType("products", "NAME"));
        Assert.Equal("numeric(10,2)", schema.GetColumnType("products", "price", true));
        Assert.Throws<InvalidOperationException>(() => schema.GetColumnType("products", "missing"));
    }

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
