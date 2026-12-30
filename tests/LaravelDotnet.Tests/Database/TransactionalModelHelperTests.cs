using System.Data;
using System.Data.Common;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentIntegrationTest SaveOrFail, duplicated-entry and nested SaveOrFail
// cases, plus Model::updateOrFail/deleteOrFail transaction contracts.
public sealed class TransactionalModelHelperTests
{
    private class User : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
        protected override IReadOnlyCollection<string> Fillable => ["id", "name"];
    }
    private sealed class SoftUser : User { public override bool UsesSoftDeletes => true; }
    private sealed class GuardedUser : Model { public override bool Timestamps => false; }
    private sealed class Audit : Model { public override bool Timestamps => false; }
    private sealed class NoSavepointTransaction(DbConnection connection) : DbTransaction
    {
        public bool Committed { get; private set; }
        public bool RolledBack { get; private set; }
        public bool Disposed { get; private set; }
        public override IsolationLevel IsolationLevel => IsolationLevel.Serializable;
        protected override DbConnection DbConnection => connection;
        public override bool SupportsSavepoints => false;
        public override void Commit() => Committed = true;
        public override void Rollback() => RolledBack = true;
        protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); }
    }

    [Fact]
    public void SaveOrFailCommitsNewModelAndPropagatesDuplicateEntry()
    {
        using var db = OpenDatabase();
        var created = new User();
        created["name"] = "new";
        Assert.True(created.SaveOrFail(db));
        Assert.True(created.Exists);
        Assert.True(created.WasRecentlyCreated);
        Assert.False(created.IsDirty());
        Assert.Equal("new", Model.Find<User>(db, created.GetKey()!)!["name"]);
        var duplicate = new User();
        duplicate["id"] = created.GetKey();
        duplicate["name"] = "different";
        Assert.Equal(1555, Assert.Throws<SqliteException>(() => duplicate.SaveOrFail(db)).SqliteExtendedErrorCode);
        Assert.Equal(3, Model.Query<User>(db).Count());
        Assert.False(duplicate.Exists);
        Assert.Equal("new", Model.Find<User>(db, created.GetKey()!)!["name"]);
    }

    [Fact]
    public void OwnedTransactionRollsBackInsertAndNestedModelWritesWhenCreatedEventFails()
    {
        using var db = OpenDatabase();
        var user = new User();
        user["name"] = "new";
        var audit = new Audit();
        audit["message"] = "nested";
        var failure = new InvalidOperationException("created callback failed");
        var events = new EventDispatcher();
        events.Listen("eloquent.created: " + typeof(User).FullName, _ =>
        {
            Assert.True(audit.SaveOrFail(db)); // Joins the current managed transaction.
            throw failure;
        });
        user.EventDispatcher = events;
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => user.SaveOrFail(db)));
        Assert.Equal(2, Model.Query<User>(db).Count());
        Assert.Equal(0, Model.Query<Audit>(db).Count());
        Assert.True(user.Exists); // Database rollback does not rewind model state.
        Assert.True(user.WasRecentlyCreated);
        Assert.True(audit.Exists);
        var next = new User();
        next["name"] = "after rollback";
        Assert.True(next.SaveOrFail(db)); // Managed transaction registration was removed.
    }

    [Fact]
    public void UpdateOrFailRollsBackAfterUpdateCallbackAndRetainsInMemoryChanges()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var failure = new InvalidOperationException("updated callback failed");
        var events = new EventDispatcher();
        events.Listen("eloquent.updated: " + typeof(User).FullName, _ => throw failure);
        user.EventDispatcher = events;
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => user.UpdateOrFail(db, Data(("name", "changed")))));
        Assert.Equal("one", Model.Find<User>(db, 1)!["name"]);
        Assert.Equal("changed", user["name"]);
        Assert.True(user.IsDirty("name"));
        Assert.True(user.WasChanged("name"));
    }

    [Fact]
    public void CommitFailureRollsBackAndRemovesManagedTransactionRegistration()
    {
        using var db = OpenDatabase();
        var audit = new Audit();
        audit["message"] = "deferred constraint";
        audit["user_id"] = 999;
        Assert.Equal(787, Assert.Throws<SqliteException>(() => audit.SaveOrFail(db)).SqliteExtendedErrorCode);
        Assert.True(audit.Exists); // Save completed before the deferred constraint failed at commit.
        Assert.True(audit.WasRecentlyCreated);
        Assert.False(audit.IsDirty());
        Assert.Equal(0, Model.Query<Audit>(db).Count());
        Assert.True(Model.Find<User>(db, 1)!.UpdateOrFail(db, Data(("name", "after failed commit"))));
        Assert.Equal("after failed commit", Model.Find<User>(db, 1)!["name"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeleteOrFailRollsBackPhysicalAndSoftDeletionAfterEvents(bool soft)
    {
        using var db = OpenDatabase();
        Model user = soft ? Model.Find<SoftUser>(db, 1)! : Model.Find<User>(db, 1)!;
        var failure = new InvalidOperationException("deleted callback failed");
        var events = new EventDispatcher();
        events.Listen("eloquent.deleted: " + user.GetType().FullName, _ => throw failure);
        user.EventDispatcher = events;
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => user.DeleteOrFail(db)));
        Assert.NotNull(Model.Find<User>(db, 1));
        Assert.Null(Model.Find<User>(db, 1)!["deleted_at"]);
        Assert.Equal(soft, user.Exists);
        Assert.Equal(soft, user.Trashed());
    }

    [Fact]
    public void UnsavedUpdateAndDeleteDoNotStartTransactionAndFillRunsBeforeUpdateTransaction()
    {
        using var closed = new SqliteConnection("Data Source=:memory:");
        var user = new GuardedUser();
        Assert.False(user.UpdateOrFail(closed, Data(("name", "ignored"))));
        Assert.False(user.DeleteOrFail(closed));
        Assert.Empty(user.GetAttributes());
        var existing = Model.Hydrate<GuardedUser>(Data(("id", 1)));
        Assert.Throws<MassAssignmentException>(() => existing.UpdateOrFail(closed, Data(("name", "guarded"))));
        Assert.Equal(ConnectionState.Closed, closed.State);
    }

    [Theory]
    [InlineData("save")]
    [InlineData("update")]
    [InlineData("delete")]
    public void EventCancellationReturnsFalseAndCommitsSuccessfulEventSideEffects(string operation)
    {
        using var db = OpenDatabase();
        var user = operation == "save" ? new User() : Model.Find<User>(db, 1)!;
        user["name"] = operation == "save" ? "new" : "one";
        var events = new EventDispatcher();
        events.Listen("eloquent." + (operation == "delete" ? "deleting" : "saving") + ": " + typeof(User).FullName, _ =>
        {
            var audit = new Audit();
            audit["message"] = "cancelled " + operation;
            Assert.True(audit.SaveOrFail(db));
            return false;
        });
        user.EventDispatcher = events;
        var result = operation switch
        {
            "save" => user.SaveOrFail(db),
            "update" => user.UpdateOrFail(db, Data(("name", "changed"))),
            _ => user.DeleteOrFail(db)
        };
        Assert.False(result);
        Assert.Equal(2, Model.Query<User>(db).Count());
        Assert.Equal("one", Model.Find<User>(db, 1)!["name"]);
        Assert.Equal("cancelled " + operation, Assert.Single(Model.Query<Audit>(db).Get())["message"]);
    }

    [Fact]
    public void NestedSaveOrFailJoinsManagedTransactionAndOuterRollbackOwnsSuccessfulWrites()
    {
        using var db = OpenDatabase();
        var manager = new DatabaseTransactions(db);
        var user = Model.Find<User>(db, 1)!;
        var callbacks = new List<string>();
        Assert.Throws<InvalidOperationException>(() => manager.Transaction<int>(transaction =>
        {
            user["name"] = "changed";
            Assert.True(user.SaveOrFail(db));
            manager.AfterCommit(() => callbacks.Add("should not run"));
            Assert.Equal("changed", Model.Find<User>(db, 1, transaction)!["name"]);
            throw new InvalidOperationException("outer rollback");
        }));
        Assert.Equal("one", Model.Find<User>(db, 1)!["name"]);
        Assert.Empty(callbacks);
        Assert.True(Model.Find<User>(db, 2)!.UpdateOrFail(db, Data(("name", "after rollback"))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedNestedUpdateRollsBackOnlySavepointAndDiscardsItsAfterCommitCallbacks(bool explicitTransaction)
    {
        using var db = OpenDatabase();
        var manager = new DatabaseTransactions(db);
        var observed = new List<string>();
        var user = Model.Find<User>(db, 1)!;
        var events = new EventDispatcher();
        events.Listen("eloquent.updated: " + typeof(User).FullName, _ =>
        {
            manager.AfterCommit(() => observed.Add("failed"));
            throw new InvalidOperationException("nested rollback");
        });
        user.EventDispatcher = events;
        manager.Transaction(transaction =>
        {
            manager.AfterCommit(() => observed.Add("outer"));
            Assert.Throws<InvalidOperationException>(() => user.UpdateOrFail(db, Data(("name", "failed")), explicitTransaction ? transaction : null));
            Assert.Equal("one", Model.Find<User>(db, 1, transaction)!["name"]);
            var other = Model.Find<User>(db, 2, transaction)!;
            Assert.True(other.UpdateOrFail(db, Data(("name", "success")), transaction));
            manager.AfterCommit(() => observed.Add("success"));
            Assert.Empty(observed);
            return true;
        });
        Assert.Equal(new[] { "outer", "success" }, observed);
        Assert.Equal("one", Model.Find<User>(db, 1)!["name"]);
        Assert.Equal("success", Model.Find<User>(db, 2)!["name"]);
    }

    [Fact]
    public void FailedCreationConflictAttemptAlsoDiscardsAfterCommitCallbacks()
    {
        using var db = OpenDatabase();
        var manager = new DatabaseTransactions(db);
        var observed = new List<string>();
        manager.Transaction(transaction =>
        {
            manager.AfterCommit(() => observed.Add("outer"));
            var events = new EventDispatcher();
            events.Listen("eloquent.creating: " + typeof(User).FullName, _ => { manager.AfterCommit(() => observed.Add("failed insert")); });
            var query = Model.Query<User>(db, transaction);
            query.EventDispatcher = events;
            Assert.False(query.CreateOrFirst(Data(("name", "one"))).WasRecentlyCreated);
            return true;
        });
        Assert.Equal(new[] { "outer" }, observed);
    }

    [Fact]
    public void ExplicitCallerTransactionUsesSavepointsAndIsNotCommittedByHelpers()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        using (var transaction = db.BeginTransaction())
        {
            new SqliteQueryBuilder("audits").Insert(db, Data(("message", "before")), transaction);
            Assert.Equal(2067, Assert.Throws<SqliteException>(() => user.UpdateOrFail(db, Data(("name", "two")), transaction)).SqliteExtendedErrorCode);
            Assert.Equal("one", Model.Find<User>(db, 1, transaction)!["name"]);
            Assert.True(user.UpdateOrFail(db, Data(("name", "changed")), transaction));
            Assert.True(Model.Find<User>(db, 2, transaction)!.DeleteOrFail(db, transaction));
            Assert.Equal(1, Model.Query<Audit>(db, transaction).Count());
            transaction.Rollback();
        }
        Assert.Equal("one", Model.Find<User>(db, 1)!["name"]);
        Assert.NotNull(Model.Find<User>(db, 2));
        Assert.Equal(0, Model.Query<Audit>(db).Count());
    }

    [Fact]
    public void ProvidersWithoutSavepointsKeepCallerOwnershipWithoutEmulation()
    {
        using var db = OpenDatabase();
        using var transaction = new NoSavepointTransaction(db);
        var unchanged = Model.Hydrate<User>(Data(("id", 1), ("name", "one")));
        Assert.True(unchanged.SaveOrFail(db, transaction)); // Clean save requires no command.
        Assert.False(transaction.Committed);
        Assert.False(transaction.RolledBack);
        Assert.False(transaction.Disposed);
    }

    private static Dictionary<string, object?> Data(params (string Key, object? Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value);

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT UNIQUE NOT NULL, deleted_at TEXT);
            INSERT INTO users (name) VALUES ('one'),('two');
            CREATE TABLE audits (id INTEGER PRIMARY KEY, message TEXT,
                user_id INTEGER REFERENCES users(id) DEFERRABLE INITIALLY DEFERRED);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
