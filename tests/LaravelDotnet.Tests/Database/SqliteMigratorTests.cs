using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class SqliteMigratorTests
{
    [Fact]
    public void RunsPendingMigrationsInNameOrderAndSkipsAppliedOnes()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var first = new Migration("001_users", (connection, transaction) =>
            new SqliteSchemaBuilder(connection, transaction).Create("users", table => table.Id()), (_, _) => { });
        var second = new Migration("002_name", (connection, transaction) =>
            new SqliteSchemaBuilder(connection, transaction).Table("users", table => table.String("name").Nullable()), (_, _) => { });
        var migrator = new SqliteMigrator(db);
        Assert.Equal(new[] { first.Name, second.Name }, migrator.Run([second, first]));
        Assert.Empty(migrator.Run([first, second]));
        Assert.Equal(1, new SqliteMigrationRepository(db).GetLastBatchNumber());
        Assert.True(new SqliteSchemaBuilder(db).HasColumn("users", "name"));
    }

    [Fact]
    public void RollsBackFailedMigrationAndItsHistory()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var failure = new Migration("001_failure", (connection, transaction) =>
        {
            new SqliteSchemaBuilder(connection, transaction).Create("temporary", table => table.Id());
            throw new InvalidOperationException("failed");
        }, (_, _) => { });
        Assert.Throws<InvalidOperationException>(() => new SqliteMigrator(db).Run([failure]));
        Assert.False(new SqliteSchemaBuilder(db).HasTable("temporary"));
        Assert.Empty(new SqliteMigrationRepository(db).GetRan());
    }
}
