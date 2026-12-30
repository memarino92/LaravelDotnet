using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class DatabaseTransactionsTests
{
    [Fact]
    public void DefersCallbacksUntilOutermostCommitAndDiscardsRolledBackCallbacks()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var transactions = new DatabaseTransactions(db);
        var observed = new List<string>();
        var result = transactions.Transaction(transaction =>
        {
            new SqliteSchemaBuilder(db, transaction).Create("users", table => table.Id());
            transactions.AfterCommit(() => observed.Add("outer"));
            transactions.Transaction(_ => { transactions.AfterCommit(() => observed.Add("inner")); return 1; });
            Assert.Throws<InvalidOperationException>(() => transactions.Transaction<int>(nested =>
            {
                new SqliteSchemaBuilder(db, nested).Create("discarded", table => table.Id());
                transactions.AfterCommit(() => observed.Add("discarded"));
                throw new InvalidOperationException("rollback");
            }));
            Assert.Empty(observed);
            return 42;
        });
        Assert.Equal(42, result);
        Assert.Equal(new[] { "outer", "inner" }, observed);
        Assert.False(new SqliteSchemaBuilder(db).HasTable("discarded"));
        Assert.True(new SqliteSchemaBuilder(db).HasTable("users"));
    }

    [Fact]
    public void RollsBackOnFailureAndKeepsCommittedDataAfterCallbackFailure()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var transactions = new DatabaseTransactions(db);
        Assert.Throws<InvalidOperationException>(() => transactions.Transaction<int>(transaction =>
        {
            new SqliteSchemaBuilder(db, transaction).Create("failed", table => table.Id());
            throw new InvalidOperationException("rollback");
        }));
        Assert.False(new SqliteSchemaBuilder(db).HasTable("failed"));
        Assert.Throws<InvalidOperationException>(() => transactions.Transaction(transaction =>
        {
            new SqliteSchemaBuilder(db, transaction).Create("committed", table => table.Id());
            transactions.AfterCommit(() => throw new InvalidOperationException("callback"));
            return 1;
        }));
        Assert.True(new SqliteSchemaBuilder(db).HasTable("committed"));
        Assert.Throws<InvalidOperationException>(() => transactions.AfterCommit(() => { }));
    }
}
