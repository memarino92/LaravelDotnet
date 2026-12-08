using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public class SqliteMigrationRepositoryTests
{
    [Fact]
    public void RecordsMigrationsByBatchAndListsLatestInRollbackOrder()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var history = new SqliteMigrationRepository(db);
        Assert.False(history.RepositoryExists());
        history.CreateRepository();
        Assert.True(history.RepositoryExists());
        Assert.Null(history.GetLastBatchNumber());
        Assert.Equal(1, history.GetNextBatchNumber());
        Assert.Empty(history.GetLast());
        history.Log("z_first", 1);
        history.Log("b_second", 2);
        history.Log("a_second", 2);
        Assert.Equal(new[] { "z_first", "a_second", "b_second" }, history.GetRan());
        Assert.Equal(2, history.GetLastBatchNumber());
        Assert.Equal(3, history.GetNextBatchNumber());
        Assert.Equal(new[] { new MigrationRecord(2, "b_second", 2), new MigrationRecord(3, "a_second", 2) }, history.GetLast());
        history.Delete("b_second");
        Assert.Equal(new[] { "z_first", "a_second" }, history.GetRan());
    }

    [Fact]
    public void SelectsRollbackStepsAcrossBatchesOrWithinOneBatch()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var history = new SqliteMigrationRepository(db);
        history.CreateRepository();
        history.Log("a", 2);
        history.Log("z", 1);
        history.Log("b", 2);
        history.Log("prior", 0);
        var newest = new MigrationRecord(3, "b", 2);
        var previous = new MigrationRecord(1, "a", 2);
        Assert.Empty(history.GetMigrations(0));
        Assert.Equal(new[] { newest }, history.GetMigrations(1));
        Assert.Equal(new[] { newest, previous, new MigrationRecord(2, "z", 1) }, history.GetMigrations(10));
        Assert.Equal(new[] { newest, previous }, history.GetMigrationsByBatch(2));
        Assert.Empty(history.GetMigrationsByBatch(9));
    }

    [Fact]
    public void LooksUpMigrationBatchesAndDropsOnlyTheConfiguredRepository()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var history = new SqliteMigrationRepository(db);
        var tenant = new SqliteMigrationRepository(db, "tenant history");
        history.CreateRepository();
        tenant.CreateRepository();
        Assert.Empty(tenant.GetMigrationBatches());
        tenant.Log("z", 2);
        tenant.Log("a", 2);
        tenant.Log("first", 1);
        tenant.Log("first", 3);
        var batches = tenant.GetMigrationBatches();
        Assert.Equal(new[] { "first", "a", "z" }, batches.Keys);
        Assert.Equal(new[] { 3, 2, 2 }, batches.Values);
        tenant.DeleteRepository();
        Assert.False(tenant.RepositoryExists());
        Assert.True(history.RepositoryExists());
    }

    [Fact]
    public void UsesTheSuppliedTableAndTransaction()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        const string name = "tenant\"history";
        var history = new SqliteMigrationRepository(db, name);
        history.CreateRepository();
        using var transaction = db.BeginTransaction();
        var pending = new SqliteMigrationRepository(db, name, transaction);
        pending.Log("tenant's migration", 1);
        Assert.Equal("tenant's migration", Assert.Single(pending.GetRan()));
        transaction.Rollback();
        Assert.Empty(history.GetRan());
        Assert.True(history.RepositoryExists());
    }
}
