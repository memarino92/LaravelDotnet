using System.Data.Common;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentModelTest::testInsertOrIgnoreProcessWithIncrementing/WithConflict/
// WithNonIncrementing/WithNamedUnique and testInsertOrIgnoreThrowsOnExistingModel.
public sealed class ModelInsertOrIgnoreTests
{
    private class User : Model
    {
        public override string Table => "users";
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class NonIncrementingUser : User { public override bool Incrementing => false; }
    private sealed class UntimedUser : User { public override bool Timestamps => false; }
    private sealed class GeneratedUser : User { protected override IReadOnlyCollection<string> Refreshes => ["label"]; }
    private sealed class Token : UuidModel
    {
        public override string Table => "tokens";
        public override bool Timestamps => false;
    }
    private sealed class Owner : Model
    {
        public override string Table => "owners";
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class TouchingUser : User
    {
        protected override IReadOnlyCollection<string> TouchedRelations => ["owner"];
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "owner" => BelongsTo<Owner>(connection, "owner_id", transaction: transaction, relationName: name),
            _ => base.BuildRelationship(name, connection, transaction)
        };
    }

    [Fact]
    public void SuccessfulInsertSetsGeneratedKeyStateTimestampsAndEvents()
    {
        using var db = OpenDatabase();
        var user = New<User>("first");
        var events = Observe(user);
        Assert.True(user.SaveOrIgnore(db));
        Assert.Equal(1L, user.GetKey());
        Assert.True(user.Exists);
        Assert.True(user.WasRecentlyCreated);
        Assert.False(user.IsDirty());
        Assert.Equal("2026-03-26 00:00:00", user["updated_at"]);
        Assert.Equal(new[] { "saving", "creating", "created", "saved" }, events);
        Assert.Equal("first", Model.Find<User>(db, 1)!["name"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConflictDoesNotClaimThePreviouslyInsertedKeyOrFireCompletionEvents(bool namedTarget)
    {
        using var db = OpenDatabase();
        Assert.True(New<User>("first").SaveOrIgnore(db));
        var user = New<User>("first");
        var events = Observe(user);
        Assert.False(namedTarget ? user.SaveOrIgnore(db, "name") : user.SaveOrIgnore(db));
        Assert.Null(user.GetKey());
        Assert.False(user.Exists);
        Assert.False(user.WasRecentlyCreated);
        Assert.True(user.IsDirty());
        Assert.Equal(new[] { "saving", "creating" }, events);
        Assert.Equal(1, Model.Query<User>(db).Count());
    }

    [Fact]
    public void NonIncrementingModelsDoNotAdoptTheReturnedDatabaseKey()
    {
        using var db = OpenDatabase();
        var user = New<NonIncrementingUser>("first");
        var events = Observe(user);
        Assert.True(user.SaveOrIgnore(db));
        Assert.Null(user.GetKey());
        Assert.True(user.Exists);
        Assert.True(user.WasRecentlyCreated);
        Assert.Equal(new[] { "saving", "creating", "created", "saved" }, events);
        Assert.Equal(1, Model.Query<User>(db).Count());
    }

    [Fact]
    public void ExplicitKeysAndRefreshedGeneratedColumnsAreReadyBeforeCreatedEvent()
    {
        using var db = OpenDatabase();
        var user = New<GeneratedUser>("first");
        user["id"] = 42;
        var dispatcher = new EventDispatcher();
        user.EventDispatcher = dispatcher;
        object? labelAtEvent = null;
        dispatcher.Listen("eloquent.created: " + typeof(GeneratedUser).FullName, _ => { labelAtEvent = user["label"]; });
        Assert.True(user.SaveOrIgnore(db));
        Assert.Equal(42L, user.GetKey());
        Assert.Equal("FIRST", labelAtEvent);
        Assert.Equal("FIRST", user.GetOriginal("label"));
    }

    [Fact]
    public void UniqueStringKeysAreGeneratedBeforeCreatingAndRetainedOnConflict()
    {
        using var db = OpenDatabase();
        var first = New<Token>("first");
        var events = new EventDispatcher();
        first.EventDispatcher = events;
        object? creatingKey = null;
        events.Listen("eloquent.creating: " + typeof(Token).FullName, _ => { creatingKey = first.GetKey(); });
        Assert.True(first.SaveOrIgnore(db));
        Assert.Equal(creatingKey, first.GetKey());
        Assert.True(Guid.TryParse((string?)first.GetKey(), out _));
        var duplicate = New<Token>("first");
        Assert.False(duplicate.SaveOrIgnore(db));
        Assert.False(duplicate.Exists);
        Assert.NotNull(duplicate.GetKey());
        Assert.NotEqual(first.GetKey(), duplicate.GetKey());
    }

    [Theory]
    [InlineData("saving")]
    [InlineData("creating")]
    public void CancellationPreventsInsertAndCompletionEvents(string cancelledEvent)
    {
        using var db = OpenDatabase();
        var user = New<User>("first");
        var observed = Observe(user);
        user.EventDispatcher!.Listen("eloquent." + cancelledEvent + ": " + typeof(User).FullName, _ => false);
        Assert.False(user.SaveOrIgnore(db));
        Assert.False(user.Exists);
        Assert.Equal(cancelledEvent == "saving" ? new[] { "saving" } : new[] { "saving", "creating" }, observed);
        Assert.Equal(0, Model.Query<User>(db).Count());
    }

    [Fact]
    public void ExistingModelsAreRejectedBeforeEventsOrDatabaseAccess()
    {
        using var db = OpenDatabase();
        var user = New<User>("first");
        Assert.True(user.Save(db));
        var events = Observe(user);
        db.Close();
        Assert.Throws<InvalidOperationException>(() => user.SaveOrIgnore(db));
        Assert.Empty(events);
    }

    [Fact]
    public void IgnoredModelsCanBeRetriedAfterChangingTheConflictingAttribute()
    {
        using var db = OpenDatabase();
        Assert.True(New<User>("first").SaveOrIgnore(db));
        var user = New<User>("first");
        Assert.False(user.SaveOrIgnore(db));
        user["name"] = "retry";
        Assert.True(user.SaveOrIgnore(db));
        Assert.Equal("retry", Model.Find<User>(db, user.GetKey()!)!["name"]);
        Assert.False(user.IsDirty());
    }

    [Fact]
    public void OnlySuccessfulInsertsTouchOwnersAndSuppliedTransactionsCoverBothWrites()
    {
        using var db = OpenDatabase();
        Assert.True(New<User>("first").SaveOrIgnore(db));
        var duplicate = New<TouchingUser>("first");
        duplicate["owner_id"] = 1;
        Assert.False(duplicate.SaveOrIgnore(db));
        Assert.Equal("2020-01-01 00:00:00", Model.Find<Owner>(db, 1)!["updated_at"]);
        using (var transaction = db.BeginTransaction())
        {
            var user = New<TouchingUser>("second");
            user["owner_id"] = 1;
            Assert.True(user.SaveOrIgnore(db, transaction));
            Assert.Equal("2026-03-26 00:00:00", Model.Find<Owner>(db, 1, transaction)!["updated_at"]);
            transaction.Rollback();
        }
        Assert.Equal(1, Model.Query<User>(db).Count());
        Assert.Equal("2020-01-01 00:00:00", Model.Find<Owner>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void EmptyUntimedModelsReturnSuccessWithoutInsertOrCreatedState()
    {
        using var db = new SqliteConnection(); // Empty attributes cause no SQL.
        var user = new UntimedUser();
        var events = Observe(user);
        Assert.True(user.SaveOrIgnore(db));
        Assert.False(user.Exists);
        Assert.False(user.WasRecentlyCreated);
        Assert.Equal(new[] { "saving", "creating", "saved" }, events);
    }

    private static T New<T>(string name) where T : Model, new()
    {
        var model = new T();
        model["name"] = name;
        return model;
    }

    private static List<string> Observe(Model model)
    {
        var events = new EventDispatcher();
        model.EventDispatcher = events;
        var observed = new List<string>();
        foreach (var name in new[] { "saving", "creating", "created", "saved" })
            events.Listen("eloquent." + name + ": " + model.GetType().FullName, _ => { observed.Add(name); });
        return observed;
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, owner_id INTEGER,
                created_at TEXT, updated_at TEXT, label TEXT GENERATED ALWAYS AS (upper(name)) STORED);
            CREATE TABLE owners (id INTEGER PRIMARY KEY, created_at TEXT, updated_at TEXT);
            INSERT INTO owners VALUES (1,'2020-01-01 00:00:00','2020-01-01 00:00:00');
            CREATE TABLE tokens (id TEXT PRIMARY KEY, name TEXT UNIQUE);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
