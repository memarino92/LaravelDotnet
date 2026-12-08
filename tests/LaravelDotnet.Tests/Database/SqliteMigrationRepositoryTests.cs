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
