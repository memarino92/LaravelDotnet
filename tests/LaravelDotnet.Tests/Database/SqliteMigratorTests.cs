using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class SqliteMigratorTests
{
    [Fact]
    public void ResetsAllBatchesInReverseAppliedOrder()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var first = new Migration("001_users", (connection, transaction) =>
            new SqliteSchemaBuilder(connection, transaction).Create("users", table => table.Id()),
            (connection, transaction) => new SqliteSchemaBuilder(connection, transaction).Drop("users"));
        var second = new Migration("002_name", (connection, transaction) =>
            new SqliteSchemaBuilder(connection, transaction).Table("users", table => table.Text("name").Nullable()),
            (connection, transaction) => new SqliteSchemaBuilder(connection, transaction).DropColumns("users", "name"));
        var migrator = new SqliteMigrator(db);
        Assert.Empty(migrator.Reset([first, second]));
        migrator.Run([first, second], step: true);
        new SqliteMigrationRepository(db).Log("003_unavailable", 3);
        Assert.Equal(new[] { second.Name, first.Name }, migrator.Reset([first, second]));
        Assert.Equal(new[] { "003_unavailable" }, new SqliteMigrationRepository(db).GetRan());
        Assert.False(new SqliteSchemaBuilder(db).HasTable("users"));
        Assert.Empty(migrator.Reset([first, second]));
    }

    [Fact]
    public void RollsBackLatestBatchInReverseOrderAndCanRunAgain()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var first = new Migration("001_users", (connection, transaction) =>
            new SqliteSchemaBuilder(connection, transaction).Create("users", table => table.Id()),
            (connection, transaction) => new SqliteSchemaBuilder(connection, transaction).Drop("users"));
        var second = new Migration("002_name", (connection, transaction) =>
            new SqliteSchemaBuilder(connection, transaction).Table("users", table => table.Text("name").Nullable()),
            (connection, transaction) => new SqliteSchemaBuilder(connection, transaction).DropColumns("users", "name"));
        Migration[] migrations = [first, second];
        var migrator = new SqliteMigrator(db);
        migrator.Run(migrations);
        Assert.Equal(new[] { second.Name, first.Name }, migrator.Rollback(migrations));
        Assert.Empty(new SqliteMigrationRepository(db).GetRan());
        Assert.False(new SqliteSchemaBuilder(db).HasTable("users"));
        Assert.Equal(new[] { first.Name, second.Name }, migrator.Run(migrations, step: true));
        Assert.Equal(new[] { second.Name }, migrator.Rollback(migrations));
        Assert.Equal(new[] { first.Name }, migrator.Rollback(migrations, steps: 1));
    }

    [Fact]
    public void FailedDownPreservesSchemaAndMigrationHistory()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var migration = new Migration("001_users", (connection, transaction) =>
            new SqliteSchemaBuilder(connection, transaction).Create("users", table => table.Id()),
            (connection, transaction) =>
            {
                new SqliteSchemaBuilder(connection, transaction).Drop("users");
                throw new InvalidOperationException("failed");
            });
        var migrator = new SqliteMigrator(db);
        migrator.Run([migration]);
        Assert.Throws<InvalidOperationException>(() => migrator.Rollback([migration]));
        Assert.True(new SqliteSchemaBuilder(db).HasTable("users"));
        Assert.Equal(new[] { migration.Name }, new SqliteMigrationRepository(db).GetRan());
        Assert.Empty(migrator.Rollback([]));
    }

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
