using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentIntegrationTest Destroy identifier shapes/empty inputs and
// DatabaseEloquentSoftDeletesIntegrationTest ForceDestroy scalar/collection/model cases.
public sealed class ModelDestroyTests
{
    private class User : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
    }
    private sealed class SoftUser : User { public override bool UsesSoftDeletes => true; }
    private sealed class Catalog : Model
    {
        public override bool Timestamps => false;
        public override string KeyName => "code";
        public override bool Incrementing => false;
    }
    private sealed class BlobKey : Model
    {
        public override bool Timestamps => false;
        public override string KeyName => "key";
        public override bool Incrementing => false;
    }

    [Fact]
    public void AcceptsVariadicArrayCollectionAndModelCollectionIdentifiers()
    {
        using var db = OpenDatabase();
        Assert.Equal(3, Model.Destroy<User>(db, 1, 2, 3));
        Assert.Equal(1, Model.Destroy<User>(db, [4]));
        Assert.Equal(1, Model.Destroy<User>(db, new List<int> { 5 }));
        var models = Model.Query<User>(db).FindMany(new[] { 6, 7 });
        Assert.Equal(2, Model.Destroy<User>(db, models));
        Assert.All(models, model => Assert.True(model.Exists)); // Fresh models are deleted.
        Assert.Equal(8L, Assert.Single(Model.Query<User>(db).Get()).GetKey());
    }

    [Fact]
    public void EmptyInputsDoNotOpenConnectionOrRunQueries()
    {
        using var closed = new SqliteConnection("Data Source=:memory:");
        Assert.Equal(0, Model.Destroy<User>(closed));
        Assert.Equal(0, Model.Destroy<User>(closed, Array.Empty<int>()));
        Assert.Equal(0, Model.Destroy<User>(closed, (object?)null));
        Assert.Equal(0, Model.ForceDestroy<SoftUser>(closed));
        Assert.Equal(0, Model.ForceDestroy<SoftUser>(closed, Array.Empty<object?>()));
    }

    [Fact]
    public void DestroyUsesSoftDeleteScopeAndForceDestroyIncludesTrashedRows()
    {
        using var db = OpenDatabase();
        Assert.Equal(1, Model.Destroy<SoftUser>(db, [1, 2, 999]));
        Assert.Equal(8, Model.Query<User>(db).Count());
        Assert.Equal(2, Model.Query<SoftUser>(db).OnlyTrashed().Count());
        Assert.Equal(1, Model.ForceDestroy<SoftUser>(db, "1"));
        Assert.Null(Model.Find<User>(db, 1));
        Assert.Equal(2, Model.ForceDestroy<SoftUser>(db, new List<int> { 2, 3 }));
        Assert.Equal(5, Model.Query<User>(db).Count());
    }

    [Fact]
    public void ForceDestroyModelCollectionUsesOnlyItsKeysAndKeepsUnspecifiedTrashedRows()
    {
        using var db = OpenDatabase();
        var live = Model.Query<SoftUser>(db).Get();
        Assert.Equal(7, Model.ForceDestroy<SoftUser>(db, live));
        Assert.Equal(1L, Assert.Single(Model.Query<User>(db).Get()).GetKey());
        Assert.All(live, model => Assert.True(model.Exists));
        Assert.Throws<InvalidOperationException>(() => Model.ForceDestroy<User>(db, 1));
    }

    [Fact]
    public void EventsSeeFullFreshAttributesAndCancellationCountsOnlySuccessfulDeletes()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var events = new EventDispatcher();
        var observed = new List<string>();
        foreach (var name in new[] { "retrieved", "deleting", "deleted" })
            events.Listen("eloquent." + name + ": " + typeof(User).FullName, context =>
            {
                var user = Assert.IsType<User>(context.Payload[0]);
                Assert.Equal("user" + user.GetKey(), user["name"]);
                Assert.True(user.GetAttributes().ContainsKey("deleted_at"));
                observed.Add(name + ":" + user.GetKey());
            });
        events.Listen("eloquent.deleting: " + typeof(User).FullName,
            context => ((User)context.Payload[0]!).GetKey() is 2L ? false : (object?)null);
        Assert.Equal(2, Model.Destroy<User>(db, [1, 2, 3], events: events));
        Assert.Equal(1, db.ReaderCount);
        Assert.Equal(new[] { "retrieved:1", "retrieved:2", "retrieved:3", "deleting:1", "deleted:1", "deleting:2", "deleting:3", "deleted:3" }, observed);
        Assert.NotNull(Model.Find<User>(inner, 2));
        Assert.Null(Model.Find<User>(inner, 1));
        Assert.Null(Model.Find<User>(inner, 3));
    }

    [Fact]
    public void ForceDestroyExposesForceStateDuringDeleteAndClearsItBeforeForceDeleted()
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        var observed = new List<string>();
        foreach (var name in new[] { "forceDeleting", "deleting", "deleted", "forceDeleted" })
            events.Listen("eloquent." + name + ": " + typeof(SoftUser).FullName, context =>
            {
                var user = Assert.IsType<SoftUser>(context.Payload[0]);
                Assert.Equal(name is "deleting" or "deleted", user.IsForceDeleting());
                observed.Add(name + ":" + user.GetKey());
            });
        events.Listen("eloquent.forceDeleting: " + typeof(SoftUser).FullName,
            context => ((SoftUser)context.Payload[0]!).GetKey() is 2L ? false : (object?)null);
        Assert.Equal(2, Model.ForceDestroy<SoftUser>(db, [1, 2, 3], events: events));
        Assert.Equal(new[] { "forceDeleting:1", "deleting:1", "deleted:1", "forceDeleted:1", "forceDeleting:2", "forceDeleting:3", "deleting:3", "deleted:3", "forceDeleted:3" }, observed);
        Assert.NotNull(Model.Find<User>(db, 2));
    }

    [Fact]
    public void DuplicateMissingAndNullKeysAreNotDeletedTwice()
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        var deleted = 0;
        events.Listen("eloquent.deleted: " + typeof(User).FullName, _ => { deleted++; });
        Assert.Equal(1, Model.Destroy<User>(db, new object?[] { 2, 2, "02", null, 999 }, events: events));
        Assert.Equal(1, deleted);
        Assert.Equal(7, Model.Query<User>(db).Count());
    }

    [Fact]
    public void ModelInputsAreResolvedByKeyWithoutUsingDirtyAttributesOrMutatingSnapshots()
    {
        using var db = OpenDatabase();
        var supplied = Model.Find<User>(db, 2)!;
        supplied["name"] = "unsaved";
        var events = new EventDispatcher();
        User? deleted = null;
        events.Listen("eloquent.deleted: " + typeof(User).FullName, context => { deleted = (User)context.Payload[0]!; });
        Assert.Equal(1, Model.Destroy<User>(db, new[] { supplied, new User() }, events: events));
        Assert.NotSame(supplied, deleted);
        Assert.Equal("user2", deleted!["name"]);
        Assert.False(deleted.Exists);
        Assert.True(supplied.Exists);
        Assert.True(supplied.IsDirty("name"));
    }

    [Fact]
    public void StringsAndBinaryKeysRemainScalarAndDictionaryValuesSupplyKeys()
    {
        using var db = OpenDatabase();
        Assert.Equal(1, Model.Destroy<Catalog>(db, "12"));
        Assert.NotNull(Model.Find<Catalog>(db, "1"));
        Assert.NotNull(Model.Find<Catalog>(db, "2"));
        Assert.Equal(1, Model.Destroy<BlobKey>(db, new byte[] { 1, 2 }));
        Assert.Equal(1, Model.Query<BlobKey>(db).Count());
        Assert.Equal(2, Model.Destroy<User>(db, new Dictionary<string, int> { ["first"] = 4, ["second"] = 5 }));
    }

    [Fact]
    public void EnumeratesLazyIdsOnceAndRejectsNestedCollectionsBeforeQuerying()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var enumerations = 0;
        IEnumerable<object?> Keys()
        {
            if (++enumerations != 1) throw new InvalidOperationException("Repeated enumeration");
            yield return 2;
            yield return 3;
        }
        Assert.Equal(2, Model.Destroy<User>(db, Keys()));
        Assert.Equal(1, enumerations);
        Assert.Equal(1, db.ReaderCount);
        Assert.Throws<ArgumentException>(() => Model.Destroy<User>(db, new object?[] { new[] { 4, 5 } }));
        Assert.Equal(1, db.ReaderCount);
        Assert.NotNull(Model.Find<User>(inner, 4));
        Assert.NotNull(Model.Find<User>(inner, 5));
    }

    [Fact]
    public void RetrievalFailurePreventsAllDeletes()
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        var failure = new InvalidOperationException("retrieved callback");
        events.Listen("eloquent.retrieved: " + typeof(User).FullName, context =>
        {
            if (((User)context.Payload[0]!).GetKey() is 2L) throw failure;
        });
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => Model.Destroy<User>(db, [1, 2, 3], events: events)));
        Assert.Equal(8, Model.Query<User>(db).Count());
    }

    [Fact]
    public void FailureStopsFurtherDeletesWithoutAnImplicitBatchTransaction()
    {
        using var db = OpenDatabase();
        new SqliteQueryBuilder("references_user").Insert(db, new Dictionary<string, object?> { ["user_id"] = 2 });
        Assert.Equal(787, Assert.Throws<SqliteException>(() => Model.Destroy<User>(db, 1, 2, 3)).SqliteExtendedErrorCode);
        Assert.Null(Model.Find<User>(db, 1));
        Assert.NotNull(Model.Find<User>(db, 2));
        Assert.NotNull(Model.Find<User>(db, 3));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CallerTransactionCanRollBackAllSuccessfulDeletesBeforeFailure(bool force)
    {
        using var db = OpenDatabase();
        new SqliteQueryBuilder("references_user").Insert(db, new Dictionary<string, object?> { ["user_id"] = 2 });
        using (var transaction = db.BeginTransaction())
        {
            Assert.Throws<SqliteException>(() => force
                ? Model.ForceDestroy<SoftUser>(db, [1, 2, 3], transaction)
                : Model.Destroy<User>(db, [1, 2, 3], transaction));
            transaction.Rollback();
        }
        Assert.Equal(8, Model.Query<User>(db).Count());
        Assert.NotNull(Model.Find<User>(db, 1));
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, deleted_at TEXT);
            INSERT INTO users VALUES (1,'user1','2020-01-01'),(2,'user2',NULL),(3,'user3',NULL),(4,'user4',NULL),
                (5,'user5',NULL),(6,'user6',NULL),(7,'user7',NULL),(8,'user8',NULL);
            CREATE TABLE references_user (user_id INTEGER REFERENCES users(id));
            CREATE TABLE catalogs (code TEXT PRIMARY KEY, name TEXT);
            INSERT INTO catalogs VALUES ('1','one'),('2','two'),('12','twelve');
            CREATE TABLE blob_keys (key BLOB PRIMARY KEY NOT NULL);
            INSERT INTO blob_keys VALUES (X'0102'),(X'0304');
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
