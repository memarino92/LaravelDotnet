using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// Model::update/updateQuietly, Model/SoftDeletes quiet lifecycle wrappers,
// DatabaseEloquentIntegrationTest update contracts and DatabaseEloquentModelTest replicateQuietly.
public sealed class ModelLifecycleHelperTests
{
    private class User : Model
    {
        public override string Table => "users";
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["id", "name", "created_at", "updated_at"];
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["name"] = new(Set: value => ((string)value!).ToUpperInvariant())
        };
    }
    private sealed class PlainUser : User { public override bool UsesSoftDeletes => false; }
    private sealed class GuardedUser : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
    }
    private sealed class Address(string street) { public string Street { get; set; } = street; }
    private sealed class GeneratedUser : User
    {
        protected override IReadOnlyCollection<string> Refreshes => ["label"];
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["address"] = new(Get: _ => new Address((string?)GetAttribute("street") ?? ""),
                Set: value => new Dictionary<string, object?> { ["street"] = ((Address)value!).Street }, Cache: true)
        };
    }

    [Fact]
    public void UnsavedUpdatesReturnFalseWithoutFillingOrQuerying()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var user = new GuardedUser();
        user["name"] = "Original";
        Assert.False(user.Update(db, Data(("name", "Ignored"))));
        Assert.False(user.UpdateQuietly(db, Data(("name", "Ignored"))));
        Assert.Equal("Original", user["name"]);
        Assert.False(user.Exists);
        Assert.Equal(0, db.ReaderCount);
    }

    [Fact]
    public void UpdateFillsAllowedValuesAndWritesOnlyDirtyFieldsWithNormalEvents()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        new SqliteQueryBuilder("users").Where("id", 1).Update(db, Data(("votes", 99)));
        var events = new EventDispatcher();
        var observed = Observe<User>(events);
        user.EventDispatcher = events;
        Assert.True(user.Update(db, Data(("name", "changed"), ("secret", "ignored"))));
        Assert.Equal(new[] { "saving", "updating", "updated", "saved" }, observed);
        Assert.Equal("CHANGED", user["name"]);
        Assert.Equal("keep", user["secret"]);
        Assert.True(user.WasChanged("name"));
        Assert.False(user.IsDirty());
        var fresh = Model.Find<User>(db, 1)!;
        Assert.Equal(99L, fresh["votes"]);
        Assert.Equal("2026-03-26 00:00:00", fresh["updated_at"]);
        var guarded = Model.Find<GuardedUser>(db, 1)!;
        Assert.Throws<MassAssignmentException>(() => guarded.UpdateQuietly(db, Data(("name", "blocked"))));
        Assert.Equal("CHANGED", Model.Find<User>(db, 1)!["name"]);
    }

    [Fact]
    public void UpdateTargetsOriginalPrimaryKeyAndPreservesExplicitTimestamps()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 2)!;
        Assert.True(user.Update(db, Data(("id", 100), ("name", "moved"),
            ("created_at", "2020-01-01 00:00:00"), ("updated_at", "2020-01-02 00:00:00"))));
        Assert.Null(Model.Find<User>(db, 2));
        var fresh = Model.Find<User>(db, 100)!;
        Assert.Equal("MOVED", fresh["name"]);
        Assert.Equal("2020-01-01 00:00:00", fresh["created_at"]);
        Assert.Equal("2020-01-02 00:00:00", fresh["updated_at"]);
        Assert.Equal(100L, user.GetKey());
    }

    [Fact]
    public void QuietUpdateBypassesCancellationWhileNormalUpdateKeepsDirtyState()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var events = new EventDispatcher();
        var calls = 0;
        events.Listen("eloquent.saving: " + typeof(User).FullName, _ => { calls++; return false; });
        user.EventDispatcher = events;
        Assert.False(user.Update(db, Data(("name", "cancelled"))));
        Assert.True(user.IsDirty("name"));
        Assert.Equal("Original", Model.Find<User>(db, 1)!["name"]);
        Assert.True(user.UpdateQuietly(db, Data(("name", "quiet"))));
        Assert.Equal("QUIET", Model.Find<User>(db, 1)!["name"]);
        Assert.False(user.IsDirty());
        Assert.Equal(1, calls);
        Assert.False(user.Update(db, Data(("name", "cancelled again"))));
        Assert.Equal(2, calls);
        Assert.Same(events, user.EventDispatcher);
    }

    [Fact]
    public void QuietSoftDeleteRestoreAndForceDeleteRetainOrdinaryModelState()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 2)!;
        var events = new EventDispatcher();
        var observed = Observe<User>(events);
        user.EventDispatcher = events;
        Assert.True(user.DeleteQuietly(db));
        Assert.True(user.Exists);
        Assert.True(user.Trashed());
        Assert.False(user.IsDirty());
        Assert.Null(Model.Find<User>(db, 2));
        Assert.True(user.RestoreQuietly(db));
        Assert.True(user.Exists);
        Assert.False(user.Trashed());
        Assert.False(user.IsDirty());
        Assert.NotNull(Model.Find<User>(db, 2));
        Assert.True(user.ForceDeleteQuietly(db));
        Assert.False(user.Exists);
        Assert.Null(Model.Query<User>(db).WithTrashed().Find(2));
        Assert.Empty(observed);
        Assert.Same(events, user.EventDispatcher);
    }

    [Fact]
    public void QuietPhysicalDeleteBypassesDeletingCancellationAndDoesNotInsertUnsavedModels()
    {
        using var db = OpenDatabase();
        var user = Model.Find<PlainUser>(db, 2)!;
        var events = new EventDispatcher();
        var calls = 0;
        events.Listen("eloquent.deleting: " + typeof(PlainUser).FullName, _ => { calls++; return false; });
        user.EventDispatcher = events;
        Assert.False(user.Delete(db));
        Assert.True(user.Exists);
        Assert.True(user.DeleteQuietly(db));
        Assert.False(user.Exists);
        Assert.Equal(1, calls);
        Assert.Null(Model.Find<PlainUser>(db, 2));
        Assert.False(new PlainUser().DeleteQuietly(db));
        Assert.Equal(1, Model.Query<PlainUser>(db).Count());
    }

    [Fact]
    public void FailedQuietForceDeleteRestoresEventsAndSoftDeleteMode()
    {
        using var db = OpenDatabase();
        new SqliteQueryBuilder("references_user").Insert(db, Data(("user_id", 1)));
        var user = Model.Find<User>(db, 1)!;
        var events = new EventDispatcher();
        var observed = Observe<User>(events);
        user.EventDispatcher = events;
        Assert.Equal(787, Assert.Throws<SqliteException>(() => user.ForceDeleteQuietly(db)).SqliteExtendedErrorCode);
        Assert.True(user.Exists);
        Assert.Empty(observed);
        Assert.True(user.Delete(db));
        Assert.Equal(new[] { "deleting", "trashed", "deleted" }, observed);
        Assert.True(user.Exists);
        Assert.True(user.Trashed());
        Assert.NotNull(Model.Find<PlainUser>(db, 1));
        Assert.Same(events, user.EventDispatcher);
    }

    [Fact]
    public void UnsupportedQuietRestoreDoesNotLeaveEventSuppressionEnabled()
    {
        using var db = OpenDatabase();
        var user = Model.Find<PlainUser>(db, 1)!;
        var events = new EventDispatcher();
        var observed = Observe<PlainUser>(events);
        user.EventDispatcher = events;
        Assert.Throws<InvalidOperationException>(() => user.RestoreQuietly(db));
        Assert.True(user.Update(db, Data(("name", "changed"))));
        Assert.Equal(new[] { "saving", "updating", "updated", "saved" }, observed);
    }

    [Fact]
    public void QuietReplicationMergesCachedValuesExcludesGeneratedFieldsAndPreservesFutureEvents()
    {
        using var db = OpenDatabase();
        var original = Model.Find<GeneratedUser>(db, 1)!;
        original["laravel_through_key"] = 123;
        Assert.IsType<Address>(original["address"]).Street = "Cached change";
        original.SetRelation("cached", new object());
        var events = new EventDispatcher();
        var observed = Observe<GeneratedUser>(events);
        original.EventDispatcher = events;
        var copy = Assert.IsType<GeneratedUser>(original.ReplicateQuietly(["secret"]));
        Assert.Empty(observed);
        Assert.False(copy.Exists);
        Assert.Null(copy.GetKey());
        Assert.Equal("Original", copy["name"]);
        Assert.Equal("Cached change", copy["street"]);
        Assert.Empty(copy.GetOriginal());
        Assert.True(copy.IsDirty("name"));
        Assert.All(new[] { "created_at", "updated_at", "label", "laravel_through_key", "secret" }, key => Assert.False(copy.GetAttributes().ContainsKey(key)));
        Assert.Same(original.GetRelation("cached"), copy.GetRelation("cached"));
        Assert.Same(events, copy.EventDispatcher);
        Assert.True(copy.Save(db));
        Assert.Equal(new[] { "saving", "creating", "created", "saved" }, observed);
        Assert.Equal("Original:1", copy["label"]);
        Assert.NotEqual(original.GetKey(), copy.GetKey());
        observed.Clear();
        original.Replicate();
        Assert.Equal(new[] { "replicating" }, observed);
    }

    [Fact]
    public void QuietLifecycleWritesUseCallerTransactionWithoutResettingModelStateOnRollback()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 2)!;
        var events = new EventDispatcher();
        var observed = Observe<User>(events);
        user.EventDispatcher = events;
        using (var transaction = db.BeginTransaction())
        {
            Assert.True(user.UpdateQuietly(db, Data(("name", "transactional")), transaction));
            Assert.True(user.DeleteQuietly(db, transaction));
            Assert.True(user.RestoreQuietly(db, transaction));
            Assert.True(user.ForceDeleteQuietly(db, transaction));
            transaction.Rollback();
        }
        Assert.Empty(observed);
        Assert.False(user.Exists);
        var fresh = Model.Find<User>(db, 2)!;
        Assert.Equal("Other", fresh["name"]);
        Assert.False(fresh.Trashed());
        Assert.Equal("old", fresh["updated_at"]);
    }

    private static List<string> Observe<TModel>(EventDispatcher events) where TModel : Model
    {
        var observed = new List<string>();
        foreach (var name in new[] { "saving", "saved", "creating", "created", "updating", "updated", "deleting", "deleted", "trashed", "restoring", "restored", "forceDeleting", "forceDeleted", "replicating" })
            events.Listen("eloquent." + name + ": " + typeof(TModel).FullName, _ => { observed.Add(name); });
        return observed;
    }

    private static Dictionary<string, object?> Data(params (string Key, object? Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value);

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, votes INTEGER, secret TEXT, street TEXT,
                created_at TEXT, updated_at TEXT, deleted_at TEXT,
                label TEXT GENERATED ALWAYS AS (name || ':' || votes) VIRTUAL);
            INSERT INTO users (name,votes,secret,street,created_at,updated_at) VALUES
                ('Original',1,'keep','Original street','old','old'),('Other',2,'keep','Other street','old','old');
            CREATE TABLE references_user (user_id INTEGER REFERENCES users(id));
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
