using System.Data.Common;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentBelongsToManyOrFailTest, with failure/transaction ownership assertions.
public sealed class TransactionalPivotMutationTests
{
    private class Timed : Model
    {
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class User : Timed
    {
        public override string Table => "users";
        protected override IReadOnlyCollection<string> TouchedRelations => ["roles"];
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "roles" => BelongsToMany<Role>(connection, "role_user", "user_id", "role_id", transaction: transaction),
            _ => base.BuildRelationship(name, connection, transaction)
        };
    }
    private sealed class Role : Timed
    {
        public override string Table => "roles";
        protected override IReadOnlyCollection<string> TouchedRelations => ["users"];
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "users" => BelongsToMany<User>(connection, "role_user", "role_id", "user_id", transaction: transaction),
            _ => base.BuildRelationship(name, connection, transaction)
        };
    }

    [Fact]
    public void SyncVariantsReturnChangesAndPreserveSharedOrPerRecordPivotValues()
    {
        using var db = OpenDatabase();
        var relation = Relation(db);
        var first = relation.SyncOrFail(new[] { 1, 2 });
        Assert.Equal(new object?[] { 1L, 2L }, first.Attached);
        Assert.Empty(first.Detached);
        Assert.Empty(first.Updated);
        var second = relation.SyncWithoutDetachingOrFail(new[] { 2, 3 });
        Assert.Equal(new object?[] { 3L }, second.Attached);
        Assert.Empty(second.Detached);
        Assert.Equal(3, relation.Count());
        var third = relation.SyncWithPivotValuesOrFail(new[] { 1, 2 }, Data(("active", 1)));
        Assert.Equal(new object?[] { 3L }, third.Detached);
        Assert.Equal(new object?[] { 1L, 2L }, third.Updated);
        Assert.All(new SqliteQueryBuilder("role_user").Get(db), row => Assert.Equal(1L, row["active"]));
        var fourth = relation.SyncRecordsOrFail([new(1, Data(("active", 0))), new(3, Data(("active", 1)))]);
        Assert.Equal(new object?[] { 1L }, fourth.Updated);
        Assert.Equal(new object?[] { 3L }, fourth.Attached);
        Assert.Equal(new object?[] { 2L }, fourth.Detached);
    }

    [Fact]
    public void AttachDetachUpdateAndToggleVariantsRetainTheirResults()
    {
        using var db = OpenDatabase();
        var relation = Relation(db);
        relation.AttachOrFail(1, Data(("active", 1)));
        relation.AttachManyOrFail(new[] { 2, 3 });
        Assert.Equal(1, relation.UpdateExistingPivotOrFail(2, Data(("active", 1))));
        Assert.Equal(1, relation.DetachOrFail(3));
        var toggle = relation.ToggleOrFail(new[] { 1, 3 });
        Assert.Equal(new object?[] { 1L }, toggle.Detached);
        Assert.Equal(new object?[] { 3L }, toggle.Attached);
        var records = relation.ToggleRecordsOrFail([new(2), new(1, Data(("active", 1)))]);
        Assert.Equal(new object?[] { 2L }, records.Detached);
        Assert.Equal(new object?[] { 1L }, records.Attached);
        Assert.Equal(1, relation.DetachManyOrFail(new[] { 1 }));
        Assert.Equal(1, relation.DetachOrFail());
        Assert.Empty(relation.AllRelatedIds());
    }

    [Theory]
    [InlineData("sync")]
    [InlineData("sync-records")]
    [InlineData("toggle")]
    [InlineData("toggle-records")]
    public void LaterConstraintFailureRollsBackEarlierDetachesUpdatesAndAttachments(string operation)
    {
        using var db = OpenDatabase();
        var relation = Relation(db);
        relation.Attach(1, Data(("active", 1)), touch: false);
        Assert.Throws<SqliteException>(() =>
        {
            switch (operation)
            {
                case "sync": relation.SyncOrFail(new[] { 2, 99 }); break;
                case "sync-records": relation.SyncRecordsOrFail([new(1, Data(("active", 0))), new(99)]); break;
                case "toggle": relation.ToggleOrFail(new[] { 1, 2, 99 }); break;
                case "toggle-records": relation.ToggleRecordsOrFail([new(1), new(2), new(99)]); break;
            }
        });
        Assert.Equal(new object?[] { 1L }, relation.AllRelatedIds());
        Assert.Equal(1L, Assert.Single(new SqliteQueryBuilder("role_user").Get(db))["active"]);
        Assert.Equal("2020-01-01 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void TouchFailureRollsBackPivotAndParentWritesAndLeavesRelationReusable()
    {
        using var db = OpenDatabase();
        var relation = Relation(db);
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TRIGGER reject_role_touch BEFORE UPDATE OF updated_at ON roles BEGIN SELECT RAISE(ABORT,'touch failed'); END";
        command.ExecuteNonQuery();
        Assert.Throws<SqliteException>(() => relation.AttachOrFail(1));
        Assert.Empty(relation.AllRelatedIds());
        Assert.Equal("2020-01-01 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
        Assert.Equal("2020-01-01 00:00:00", Model.Find<Role>(db, 1)!["updated_at"]);
        command.CommandText = "DROP TRIGGER reject_role_touch";
        command.ExecuteNonQuery();
        relation.AttachOrFail(2);
        Assert.Equal(new object?[] { 2L }, relation.AllRelatedIds());
        Assert.Equal("2026-03-26 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailureInsideCallerTransactionUsesSavepointAndPreservesEarlierWork(bool explicitTransaction)
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var manager = new DatabaseTransactions(db);
        var observed = new List<string>();
        manager.Transaction(transaction =>
        {
            new SqliteQueryBuilder("role_user").Insert(db, Data(("user_id", 1), ("role_id", 1), ("active", 1)), transaction);
            manager.AfterCommit(() => observed.Add("outer"));
            var relation = user.BelongsToMany<Role>(db, "role_user", "user_id", "role_id", transaction: explicitTransaction ? transaction : null);
            var events = new EventDispatcher();
            user.EventDispatcher = events;
            events.Listen("eloquent.saved: " + typeof(User).FullName, (Func<EventContext, object?>)(_ =>
            {
                manager.AfterCommit(() => observed.Add("rolled back"));
                throw new InvalidOperationException("parent event failed");
            }));
            Assert.Throws<InvalidOperationException>(() => relation.AttachOrFail(2));
            Assert.Equal(new object?[] { 1L }, new SqliteQueryBuilder("role_user").Get(db, transaction: transaction).Select(row => row["role_id"]));
            user.EventDispatcher = null;
            new SqliteQueryBuilder("roles").Where("id", 3).Update(db, Data(("name", "Outer work")), transaction);
            return true;
        });
        Assert.Equal(new[] { "outer" }, observed);
        Assert.Equal("Outer work", Model.Find<Role>(db, 3)!["name"]);
        Assert.Equal(new object?[] { 1L }, Relation(db).AllRelatedIds());
    }

    [Fact]
    public void ExplicitExternalTransactionIsNotCommittedBySuccessfulWrapper()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        using (var transaction = db.BeginTransaction())
        {
            var relation = user.BelongsToMany<Role>(db, "role_user", "user_id", "role_id", transaction: transaction);
            relation.AttachManyOrFail(new[] { 1, 2 });
            Assert.Equal(2, relation.Count());
            transaction.Rollback();
        }
        Assert.Empty(Relation(db).AllRelatedIds());
        Assert.Equal("2020-01-01 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void TransactionCopiesPreservePivotConstraintsAndDoNotFirePublicCloneCallbacks()
    {
        using var db = OpenDatabase();
        var relation = Relation(db).WherePivot("active", 1);
        var clones = 0;
        relation.OnClone(_ => { clones++; });
        relation.AttachOrFail(1, Data(("active", 1)), touch: false);
        relation.AttachOrFail(2, Data(("active", 0)), touch: false);
        Assert.Equal(0, clones);
        Assert.Equal(1, relation.DetachOrFail(touch: false));
        Assert.Equal(2L, Assert.Single(new SqliteQueryBuilder("role_user").Get(db))["role_id"]);
        relation.Clone();
        Assert.Equal(1, clones);
        relation.AttachOrFail(3, Data(("active", 1)), touch: false);
        Assert.Equal(new object?[] { 3L }, relation.AllRelatedIds());
    }

    [Fact]
    public void PolymorphicTransactionsPreserveDiscriminatorAndPivotAttributes()
    {
        using var db = OpenDatabase();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE assignables (assignable_id INTEGER, assignable_type TEXT, role_id INTEGER, active INTEGER)";
        command.ExecuteNonQuery();
        var user = Model.Find<User>(db, 1)!;
        var relation = user.MorphToMany<Role>(db, "assignable", table: "assignables", foreignPivotKey: "assignable_id", relatedPivotKey: "role_id")
            .Named("assigned", "notConfigured");
        relation.AttachOrFail(1, Data(("active", 1)), touch: false);
        var row = Assert.Single(new SqliteQueryBuilder("assignables").Get(db));
        Assert.Equal(user.MorphClass, row["assignable_type"]);
        Assert.Equal(1L, row["active"]);
        Assert.Equal(1, relation.DetachOrFail(1, touch: false));
    }

    private static BelongsToManyRelation<Role> Relation(DbConnection db) =>
        Model.Find<User>(db, 1)!.BelongsToMany<Role>(db, "role_user", "user_id", "role_id");
    private static Dictionary<string, object?> Data(params (string Key, object? Value)[] values) => values.ToDictionary(pair => pair.Key, pair => pair.Value);
    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, created_at TEXT, updated_at TEXT);
            CREATE TABLE roles (id INTEGER PRIMARY KEY, name TEXT, created_at TEXT, updated_at TEXT);
            CREATE TABLE role_user (user_id INTEGER REFERENCES users(id), role_id INTEGER REFERENCES roles(id),
                active INTEGER DEFAULT 0 CHECK(active IN (0,1)), PRIMARY KEY(user_id,role_id));
            INSERT INTO users VALUES (1,'Taylor','2020-01-01 00:00:00','2020-01-01 00:00:00');
            INSERT INTO roles VALUES (1,'Admin','2020-01-01 00:00:00','2020-01-01 00:00:00'),
                (2,'Editor','2020-01-01 00:00:00','2020-01-01 00:00:00'),(3,'Viewer','2020-01-01 00:00:00','2020-01-01 00:00:00');
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
