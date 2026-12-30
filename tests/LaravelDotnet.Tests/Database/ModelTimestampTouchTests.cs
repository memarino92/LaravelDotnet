using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentModelTest::testTouchMethodWithMultipleAttributes and
// DatabaseEloquentTimestampsTest timestamp column/suppression contracts.
public sealed class ModelTimestampTouchTests
{
    private class User : Model
    {
        public override string Table => "users";
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Guarded => [];
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class ChildUser : User { }
    private sealed class OtherUser : Model
    {
        public override string Table => "users";
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class UntimedUser : User { public override bool Timestamps => false; }
    private sealed class NoUpdatedUser : User { public override string? UpdatedAtColumn => null; }
    private sealed class NoCreatedUser : User { public override string? CreatedAtColumn => null; }
    private sealed class CastUser : User
    {
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string>
        {
            ["published_at"] = "datetime", ["verified_at"] = "datetime"
        };
    }
    private sealed class CompactUser : User
    {
        protected override string DateFormat => "yyyyMMddHHmmss";
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string> { ["updated_at"] = "datetime" };
    }
    private sealed class TimestampSetterUser : User
    {
        public override string? UpdatedAtColumn => "touched_at";
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["touched_at"] = new(Set: _ => 12345L)
        };
    }

    [Fact]
    public void DefaultTouchSavesDirtyAttributesAndTimestampWithOrdinaryEvents()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        user["name"] = "Changed";
        var events = new EventDispatcher();
        var observed = Observe<User>(events);
        user.EventDispatcher = events;
        Assert.True(user.Touch(db));
        Assert.Equal(new[] { "saving", "updating", "updated", "saved" }, observed);
        Assert.Equal("Changed", Model.Find<User>(db, 1)!["name"]);
        Assert.Equal("2026-03-26 00:00:00", user["updated_at"]);
        Assert.Equal("2020-01-01 00:00:00", user["created_at"]);
        Assert.False(user.IsDirty());
        observed.Clear();
        Assert.True(user.Touch(db)); // Same timestamp: no dirty update.
        Assert.Equal(new[] { "saving", "saved" }, observed);
    }

    [Fact]
    public void MultipleExplicitAttributesShareTimestampAndApplyCasts()
    {
        using var db = OpenDatabase();
        var user = Model.Find<CastUser>(db, 1)!;
        Assert.True(user.Touch(db, new[] { "published_at", "verified_at" }));
        var expected = new DateTimeOffset(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(expected, user["published_at"]);
        Assert.Equal(expected, user["verified_at"]);
        var fresh = Model.Find<CastUser>(db, 1)!;
        Assert.Equal(expected, fresh["published_at"]);
        Assert.Equal(expected, fresh["verified_at"]);
        Assert.Equal("2026-03-26 00:00:00", fresh["updated_at"]);
    }

    [Fact]
    public void DisabledTimestampsBlockDefaultTouchButExplicitAttributesStillSave()
    {
        using var db = OpenDatabase();
        var user = Model.Find<UntimedUser>(db, 1)!;
        user["name"] = "Changed";
        Assert.False(user.Touch(db));
        Assert.Equal("Original", Model.Find<User>(db, 1)!["name"]);
        Assert.True(user.Touch(db, "published_at"));
        var fresh = Model.Find<User>(db, 1)!;
        Assert.Equal("Changed", fresh["name"]);
        Assert.Equal("2026-03-26 00:00:00", fresh["published_at"]);
        Assert.Equal("2020-01-01 00:00:00", fresh["updated_at"]);
        Assert.False(user.Touch(db, Array.Empty<string>()));
    }

    [Fact]
    public void TouchCanInsertNewModelsAndRespectMissingTimestampColumns()
    {
        using var db = OpenDatabase();
        var user = new User();
        user["name"] = "New";
        Assert.True(user.Touch(db));
        Assert.True(user.WasRecentlyCreated);
        Assert.Equal(user["created_at"], user["updated_at"]);
        var createdOnly = new NoUpdatedUser();
        createdOnly["name"] = "Created only";
        Assert.True(createdOnly.Touch(db));
        Assert.Equal("2026-03-26 00:00:00", createdOnly["created_at"]);
        Assert.False(createdOnly.GetAttributes().ContainsKey("updated_at"));
        var updatedOnly = new NoCreatedUser();
        updatedOnly["name"] = "Updated only";
        Assert.True(updatedOnly.Touch(db));
        Assert.Equal("2026-03-26 00:00:00", updatedOnly["updated_at"]);
        Assert.False(updatedOnly.GetAttributes().ContainsKey("created_at"));
        var existing = Model.Find<NoUpdatedUser>(db, 1)!;
        Assert.True(existing.Touch(db)); // Instance save succeeds; bulk Touch has no column and returns null.
        Assert.Equal("2020-01-01 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void DefaultTouchPreservesDirtyTimestampWhileExplicitTouchReplacesIt()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        user["updated_at"] = "2021-01-01 00:00:00";
        Assert.True(user.Touch(db));
        Assert.Equal("2021-01-01 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
        Assert.True(user.Touch(db, "updated_at"));
        Assert.Equal("2026-03-26 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void ModelTimestampFormatAndSettersApplyToTouch()
    {
        using var db = OpenDatabase();
        var compact = Model.Find<CompactUser>(db, 1)!;
        Assert.True(compact.Touch(db));
        Assert.Equal("20260326000000", compact.GetAttributes()["updated_at"]);
        Assert.Equal(new DateTimeOffset(2026, 3, 26, 0, 0, 0, TimeSpan.Zero), Model.Find<CompactUser>(db, 1)!["updated_at"]);
        var setter = Model.Find<TimestampSetterUser>(db, 1)!;
        Assert.True(setter.Touch(db));
        Assert.Equal(12345L, setter["touched_at"]);
        Assert.Equal(12345L, Model.Find<User>(db, 1)!["touched_at"]);
    }

    [Fact]
    public void TouchQuietlySuppressesCancellationAndRestoresEventsAfterFailure()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var events = new EventDispatcher();
        var calls = 0;
        events.Listen("eloquent.saving: " + typeof(User).FullName, _ => { calls++; return false; });
        user.EventDispatcher = events;
        Assert.False(user.Touch(db));
        Assert.True(user.IsDirty("updated_at"));
        Assert.Equal("2020-01-01 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
        Assert.True(user.TouchQuietly(db, new[] { "published_at", "verified_at" }));
        Assert.Equal(1, calls);
        Assert.Throws<SqliteException>(() => user.TouchQuietly(db, "missing_column"));
        Assert.False(user.Touch(db));
        Assert.Equal(2, calls);
        Assert.Same(events, user.EventDispatcher);
    }

    [Fact]
    public void NestedSuppressionPreservesMetadataAndRestoresTimestampBehavior()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        using (Model.WithoutTimestamps<User>())
        {
            Assert.True(user.Timestamps);
            Assert.False(user.UsesTimestamps());
            Assert.True(Model.IsIgnoringTimestamps<User>());
            using (Model.WithoutTimestamps<User>()) Assert.False(user.UsesTimestamps());
            Assert.False(user.UsesTimestamps());
            Assert.True(user.Update(db, new Dictionary<string, object?> { ["name"] = "Changed" }));
            Assert.Equal("2020-01-01 00:00:00", user["updated_at"]);
            Assert.False(user.Touch(db));
        }
        Assert.True(user.UsesTimestamps());
        Assert.False(Model.IsIgnoringTimestamps<User>());
        Assert.True(user.Touch(db));
        Assert.Equal("2026-03-26 00:00:00", user["updated_at"]);
    }

    [Fact]
    public void SuppressionRespectsClassesInheritanceAndMultipleTypesAndRestoresOnExceptions()
    {
        Assert.Throws<InvalidOperationException>((Action)(() =>
        {
            using var scope = Model.WithoutTimestamps<User>();
            Assert.False(new User().UsesTimestamps());
            Assert.False(new ChildUser().UsesTimestamps());
            Assert.True(new OtherUser().UsesTimestamps());
            using (Model.WithoutTimestampsOn(typeof(User), typeof(OtherUser)))
            {
                Assert.False(new OtherUser().UsesTimestamps());
                Assert.False(new ChildUser().UsesTimestamps());
            }
            Assert.True(new OtherUser().UsesTimestamps());
            throw new InvalidOperationException("scope failure");
        }));
        Assert.True(new User().UsesTimestamps());
        Assert.True(new OtherUser().UsesTimestamps());
        using (Model.WithoutTimestamps<Model>())
        {
            Assert.False(new User().UsesTimestamps());
            Assert.False(new OtherUser().UsesTimestamps());
        }
        Assert.False(new UntimedUser().UsesTimestamps());
        using (Model.WithoutTimestamps<UntimedUser>()) Assert.False(new UntimedUser().UsesTimestamps());
        Assert.False(new UntimedUser().UsesTimestamps());
    }

    [Fact]
    public async Task SuppressionFlowsAcrossAwaitWithoutLeakingIntoIndependentExecutionContexts()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = Task.Run(async () =>
        {
            using (Model.WithoutTimestamps<User>())
            {
                entered.SetResult();
                await release.Task;
                Assert.False(new User().UsesTimestamps());
            }
            Assert.True(new User().UsesTimestamps());
        });
        try
        {
            await entered.Task;
            Assert.True(new User().UsesTimestamps());
            await Task.Run(() => Assert.True(new User().UsesTimestamps()));
        }
        finally { release.TrySetResult(); }
        await task;
        Assert.True(new User().UsesTimestamps());
    }

    [Fact]
    public void SuppressionAppliesToInsertBulkUpdateCountersUpsertAndSoftDelete()
    {
        using var db = OpenDatabase();
        using (Model.WithoutTimestamps<User>())
        {
            var created = new User();
            created["name"] = "New";
            Assert.True(created.Save(db));
            Assert.False(created.GetAttributes().ContainsKey("created_at"));
            Assert.False(created.GetAttributes().ContainsKey("updated_at"));
            Assert.Equal(1, Model.Query<User>(db).Where("id", 1).Update(new Dictionary<string, object?> { ["name"] = "Changed" }));
            Assert.Equal(1, Model.Query<User>(db).Where("id", 1).Increment("votes"));
            Assert.Equal(1, Model.Query<User>(db).Upsert(new Dictionary<string, object?> { ["id"] = 1, ["name"] = "Upserted" }, "id"));
            Assert.Null(Model.Query<User>(db).Touch());
            Assert.Equal("2020-01-01 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
            Assert.True(Model.Find<User>(db, 1)!.Delete(db));
            Assert.Equal("2020-01-01 00:00:00", Model.Query<User>(db).WithTrashed().Find(1)!["updated_at"]);
        }
    }

    [Fact]
    public void ExplicitTouchAndTimestampValuesStillWriteInsideSuppressionAndRespectTransaction()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        using (var transaction = db.BeginTransaction())
        using (Model.WithoutTimestamps<User>())
        {
            Assert.True(user.TouchQuietly(db, "published_at", transaction));
            Assert.Equal("2020-01-01 00:00:00", user["updated_at"]);
            Assert.Equal(1, Model.Query<User>(db, transaction).Where("id", 1).Update(new Dictionary<string, object?> { ["updated_at"] = "2022-01-01 00:00:00" }));
            transaction.Rollback();
        }
        var fresh = Model.Find<User>(db, 1)!;
        Assert.Null(fresh["published_at"]);
        Assert.Equal("2020-01-01 00:00:00", fresh["updated_at"]);
    }

    private static List<string> Observe<TModel>(EventDispatcher events) where TModel : Model
    {
        var observed = new List<string>();
        foreach (var name in new[] { "saving", "updating", "updated", "saved" })
            events.Listen("eloquent." + name + ": " + typeof(TModel).FullName, _ => { observed.Add(name); });
        return observed;
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, votes INTEGER DEFAULT 0,
                created_at TEXT, updated_at TEXT, published_at TEXT, verified_at TEXT, touched_at INTEGER, deleted_at TEXT);
            INSERT INTO users (name,created_at,updated_at) VALUES ('Original','2020-01-01 00:00:00','2020-01-01 00:00:00');
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
