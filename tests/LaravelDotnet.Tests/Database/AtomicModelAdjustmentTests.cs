using System.Globalization;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentIntegrationTest increment/decrement/each/quiet/refresh contracts,
// DatabaseEloquentBuilderTest bulk timestamps and custom casting testDeviableCasts.
public sealed class AtomicModelAdjustmentTests
{
    private class Counter : Model
    {
        public override string Table => "counters";
        public override bool Timestamps => false;
        protected override IReadOnlyCollection<string> Guarded => [];
    }
    private sealed class SoftCounter : Counter { public override bool UsesSoftDeletes => true; }
    private class TimedCounter : Counter
    {
        public override bool Timestamps => true;
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class NoUpdatedCounter : TimedCounter { public override string? UpdatedAtColumn => null; }
    private sealed class CustomTimestampCounter : TimedCounter
    {
        public override string? UpdatedAtColumn => "touched_at";
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["touched_at"] = new(Set: value => DateTimeOffset.Parse((string)value!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUnixTimeSeconds())
        };
    }
    private sealed class GeneratedCounter : Counter
    {
        protected override IReadOnlyCollection<string> Refreshes => ["label"];
    }
    private sealed record Money(decimal Amount);
    private sealed class MoneyCast : IDeviableAttributeCast
    {
        private static decimal Amount(object? value) => value is Money money ? money.Amount : Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        public object? Get(Model model, string key, object? value, IReadOnlyDictionary<string, object?> attributes) => new Money(Amount(value) / 100);
        public object? Set(Model model, string key, object? value, IReadOnlyDictionary<string, object?> attributes) => Amount(value) * 100;
        public object? Increment(Model model, string key, object? amount, IReadOnlyDictionary<string, object?> attributes) =>
            new Money(Amount(attributes[key]) / 100 + Amount(amount));
        public object? Decrement(Model model, string key, object? amount, IReadOnlyDictionary<string, object?> attributes) =>
            new Money(Amount(attributes[key]) / 100 - Amount(amount));
    }
    private sealed class MoneyCounter : Counter
    {
        protected override IReadOnlyDictionary<string, IAttributeCast> CustomCasts => new Dictionary<string, IAttributeCast> { ["balance"] = new MoneyCast() };
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string> { ["options"] = "array" };
    }
    private sealed class User : Model { public override bool Timestamps => false; }

    [Fact]
    public void AdjustmentsAreKeyScopedAndEachWritesAllCounters()
    {
        using var db = OpenDatabase();
        var counter = Model.Find<Counter>(db, 1)!;
        Assert.Equal(1, counter.Increment(db, "foo", 3));
        Assert.Equal(5L, counter["foo"]);
        Assert.False(counter.IsDirty());
        Assert.Equal(5L, counter.GetOriginal("foo"));
        Assert.True(counter.WasChanged("foo"));
        Assert.Equal(1, counter.Decrement(db, "foo"));
        Assert.Equal(4L, counter["foo"]);
        Assert.Equal(1, counter.IncrementEach(db, new Dictionary<string, int> { ["foo"] = 1, ["bar"] = 2 }));
        Assert.Equal(5L, counter["foo"]);
        Assert.Equal(7L, counter["bar"]);
        Assert.Equal(1, counter.DecrementEach(db, new Dictionary<string, decimal> { ["foo"] = 3, ["bar"] = 2 }));
        Assert.Equal(2L, counter["foo"]);
        Assert.Equal(5L, counter["bar"]);
        Assert.False(counter.IsDirty());
        Assert.Equal(2L, Model.Find<Counter>(db, 2)!["foo"]);
        Assert.Equal(5L, Model.Find<Counter>(db, 2)!["bar"]);
    }

    [Fact]
    public void AtomicWriteUsesDatabaseValueAndLeavesUnrelatedChangesDirty()
    {
        using var inner = OpenDatabase();
        var counter = Model.Find<Counter>(inner, 1)!;
        counter["name"] = "Unsaved";
        Execute(inner, "UPDATE counters SET foo=100 WHERE id=1");
        using var db = new CountingDbConnection(inner);
        Assert.Equal(1, counter.Increment(db, "foo", 3, Data(("category", 9))));
        Assert.Equal(0, db.ReaderCount);
        Assert.Equal(5L, counter["foo"]); // Loaded snapshot plus the delta.
        Assert.Equal(103L, Model.Find<Counter>(inner, 1)!["foo"]);
        Assert.Equal("Original", Model.Find<Counter>(inner, 1)!["name"]);
        Assert.True(counter.IsDirty("name"));
        Assert.True(counter.IsDirty("category"));
        Assert.False(counter.IsDirty("foo"));
        Assert.All(new[] { "foo", "name", "category" }, key => Assert.True(counter.WasChanged(key)));
        Assert.Equal(9L, Model.Find<Counter>(inner, 1)!["category"]);
    }

    [Fact]
    public void FiresOnlyUpdatingAndUpdatedWithChangesBeforeOriginalSync()
    {
        using var db = OpenDatabase();
        var counter = Model.Find<Counter>(db, 1)!;
        var events = new EventDispatcher();
        var names = new List<string>();
        foreach (var name in new[] { "saving", "saved", "creating", "created", "updating", "updated" })
            events.Listen("eloquent." + name + ": " + typeof(Counter).FullName, _ =>
            {
                names.Add(name);
                if (name == "updated")
                {
                    Assert.True(counter.WasChanged("foo"));
                    Assert.True(counter.IsDirty("foo"));
                }
            });
        counter.EventDispatcher = events;
        counter.Increment(db, "foo");
        counter.Decrement(db, "foo");
        counter.IncrementEach(db, new Dictionary<string, int> { ["foo"] = 1 });
        counter.DecrementEach(db, new Dictionary<string, int> { ["foo"] = 1 });
        Assert.Equal(new[] { "updating", "updated", "updating", "updated", "updating", "updated", "updating", "updated" }, names);
        Assert.False(counter.IsDirty());
    }

    [Fact]
    public void CancelledUpdateReturnsNullAndKeepsChangedMemoryWithoutWriting()
    {
        using var db = OpenDatabase();
        var counter = Model.Find<Counter>(db, 1)!;
        var events = new EventDispatcher();
        events.Listen("eloquent.updating: " + typeof(Counter).FullName, _ => false);
        counter.EventDispatcher = events;
        Assert.Null(counter.IncrementEach(db, new Dictionary<string, int> { ["foo"] = 1 }, Data(("category", 9))));
        Assert.Equal(3L, counter["foo"]);
        Assert.Equal(9, counter["category"]);
        Assert.True(counter.IsDirty());
        Assert.Empty(counter.GetChanges());
        Assert.Equal(2L, Model.Find<Counter>(db, 1)!["foo"]);
        Assert.Null(Model.Find<Counter>(db, 1)!["category"]);
    }

    [Fact]
    public void QuietVariantsSuppressEventsPreserveDispatcherAndLeaveExtrasDirty()
    {
        using var db = OpenDatabase();
        var counter = Model.Find<Counter>(db, 1)!;
        var events = new EventDispatcher();
        events.Listen("eloquent.updating: " + typeof(Counter).FullName, _ => throw new InvalidOperationException("must be quiet"));
        events.Listen("eloquent.updated: " + typeof(Counter).FullName, _ => throw new InvalidOperationException("must be quiet"));
        counter.EventDispatcher = events;
        Assert.Equal(1, counter.IncrementQuietly(db, "foo", 1, Data(("category", 1))));
        Assert.Equal(1, counter.DecrementQuietly(db, "foo", 2));
        Assert.Equal(1, counter.IncrementEachQuietly(db, new Dictionary<string, int> { ["bar"] = 1 }));
        Assert.Equal(1, counter.DecrementEachQuietly(db, new Dictionary<string, int> { ["bar"] = 3 }, Data(("category", 2))));
        Assert.Equal(1L, counter["foo"]);
        Assert.Equal(3L, counter["bar"]);
        Assert.True(counter.IsDirty("category"));
        Assert.False(counter.IsDirty("foo", "bar"));
        Assert.Same(events, counter.EventDispatcher);
        Assert.Throws<InvalidOperationException>(() => counter.Increment(db, "foo"));
    }

    [Fact]
    public void QuietSuppressionIsRestoredAfterDatabaseFailure()
    {
        using var db = OpenDatabase();
        var counter = Model.Find<Counter>(db, 1)!;
        var events = new EventDispatcher();
        var calls = 0;
        events.Listen("eloquent.updating: " + typeof(Counter).FullName, _ => { calls++; });
        counter.EventDispatcher = events;
        Assert.Throws<SqliteException>(() => counter.IncrementQuietly(db, "missing"));
        counter.Increment(db, "foo");
        Assert.Equal(1, calls);
        Assert.Same(events, counter.EventDispatcher);
    }

    [Fact]
    public void UnsavedModelAdjustsAllScopedRowsWithoutMutatingItsAttributesOrFiringEvents()
    {
        using var db = OpenDatabase();
        Execute(db, "UPDATE counters SET deleted_at='2020-01-01' WHERE id=2");
        var counter = new SoftCounter();
        counter["foo"] = 500;
        var events = new EventDispatcher();
        events.Listen("eloquent.updating: " + typeof(SoftCounter).FullName, _ => throw new InvalidOperationException("bulk write"));
        counter.EventDispatcher = events;
        Assert.Equal(1, counter.IncrementEach(db, new Dictionary<string, int> { ["foo"] = 2 }));
        Assert.Equal(500, counter["foo"]);
        Assert.False(counter.Exists);
        Assert.Equal(4L, Model.Find<Counter>(db, 1)!["foo"]);
        Assert.Equal(2L, Model.Find<Counter>(db, 2)!["foo"]);
        Assert.Equal(2, new Counter().Decrement(db, "foo"));
        Assert.Equal(3L, Model.Find<Counter>(db, 1)!["foo"]);
        Assert.Equal(1L, Model.Find<Counter>(db, 2)!["foo"]);
    }

    [Fact]
    public void ModelUsesOriginalKeyAndCanAdjustTrashedRowsWhileZeroRowsIsDistinctFromCancellation()
    {
        using var db = OpenDatabase();
        var counter = Model.Find<SoftCounter>(db, 1)!;
        counter["id"] = 99;
        Execute(db, "UPDATE counters SET deleted_at='2020-01-01' WHERE id=1");
        Assert.Equal(1, counter.Increment(db, "foo"));
        Assert.Equal(3L, Model.Find<Counter>(db, 1)!["foo"]);
        Execute(db, "DELETE FROM counters WHERE id=1");
        Assert.Equal(0, counter.Increment(db, "foo"));
        Assert.False(counter.IsDirty("foo"));
        Assert.True(counter.IsDirty("id"));
    }

    [Fact]
    public void BulkQueryAdjustmentsHonorScopesPaginationAndTimestampsWithoutModelEvents()
    {
        using var db = OpenDatabase();
        Execute(db, "UPDATE counters SET deleted_at='2020-01-01' WHERE id=2");
        Assert.Equal(1, Model.Query<SoftCounter>(db).Increment("foo", 2));
        Assert.Equal(2L, Model.Find<Counter>(db, 2)!["foo"]);
        var query = Model.Query<TimedCounter>(db).OrderBy("id", "desc").Limit(1);
        Assert.Equal(1, query.IncrementEach(new Dictionary<string, decimal> { ["foo"] = 2, ["bar"] = 3 }));
        Assert.Equal(4L, Model.Find<Counter>(db, 2)!["foo"]);
        Assert.Equal(8L, Model.Find<Counter>(db, 2)!["bar"]);
        Assert.Equal("2026-03-26 00:00:00", Model.Find<Counter>(db, 2)!["updated_at"]);
        Assert.Equal(1, query.Decrement("bar", 1, Data(("updated_at", "explicit"))));
        Assert.Equal("explicit", Model.Find<Counter>(db, 2)!["updated_at"]);
        Assert.Equal(1, Model.Query<SoftCounter>(db).OnlyTrashed().DecrementEach(new Dictionary<string, decimal> { ["foo"] = 1 }));
        Assert.Equal(3L, Model.Find<Counter>(db, 2)!["foo"]);
    }

    [Fact]
    public void TimestampSetterAndNullUpdatedAtAreRespectedAndMemoryIsNotImplicitlyRefreshed()
    {
        using var db = OpenDatabase();
        var model = Model.Find<TimedCounter>(db, 1)!;
        model.Increment(db, "foo");
        Assert.Equal("old", model["updated_at"]);
        Assert.Equal("2026-03-26 00:00:00", Model.Find<Counter>(db, 1)!["updated_at"]);
        Assert.Equal(1, Model.Query<NoUpdatedCounter>(db).Where("id", 2).Increment("foo"));
        Assert.Equal("old", Model.Find<Counter>(db, 2)!["updated_at"]);
        Assert.Equal(1, Model.Query<CustomTimestampCounter>(db).Where("id", 1).Increment("foo"));
        Assert.Equal(new DateTimeOffset(2026, 3, 26, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds(), Model.Find<Counter>(db, 1)!["touched_at"]);
    }

    [Fact]
    public void JoinedRelationBulkWriteNormalizesQualifiedAssignments()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var relation = user.BelongsToMany<TimedCounter>(db, "counter_user", relatedPivotKey: "counter_id");
        Assert.Equal(1, relation.Increment("counters.foo", 2, Data(("counters.updated_at", "qualified"))));
        Assert.Equal(4L, Model.Find<Counter>(db, 1)!["foo"]);
        Assert.Equal("qualified", Model.Find<Counter>(db, 1)!["updated_at"]);
        Assert.Equal(2L, Model.Find<Counter>(db, 2)!["foo"]);
    }

    [Fact]
    public void DeviableCastEncodesDatabaseDeltaWithoutReplacingDomainValueAndSerializesExtras()
    {
        using var db = OpenDatabase();
        var counter = Model.Find<MoneyCounter>(db, 1)!;
        Assert.Equal(new Money(1.25m), counter["balance"]);
        counter.Increment(db, "balance", 2.5m, Data(("options", new Dictionary<string, object?> { ["enabled"] = true })));
        Assert.Equal(new Money(3.75m), counter["balance"]);
        Assert.Equal(375L, Model.Find<Counter>(db, 1)!["balance"]);
        counter.Decrement(db, "balance", new Money(0.5m));
        Assert.Equal(new Money(3.25m), counter["balance"]);
        counter.IncrementEach(db, new Dictionary<string, object?> { ["balance"] = new Money(1.5m), ["foo"] = 1 });
        Assert.Equal(new Money(4.75m), counter["balance"]);
        Assert.Equal(475L, Model.Find<Counter>(db, 1)!["balance"]);
        Assert.False(counter.IsDirty("balance", "foo"));
        Assert.True(counter.IsDirty("options"));
        Assert.Equal("{\"enabled\":true}", Model.Find<Counter>(db, 1)!["options"]);
    }

    [Fact]
    public void ConfiguredGeneratedAttributesRefreshAfterSaveAndAdjustmentsBeforeEvents()
    {
        using var db = OpenDatabase();
        var generated = new GeneratedCounter();
        generated["foo"] = 1;
        generated["first_name"] = "Taylor";
        generated["last_name"] = "Otwell";
        var events = new EventDispatcher();
        var labels = new List<string>();
        foreach (var name in new[] { "created", "updated" })
            events.Listen("eloquent." + name + ": " + typeof(GeneratedCounter).FullName,
                _ => labels.Add((string)generated["label"]!));
        generated.EventDispatcher = events;
        Assert.True(generated.Save(db));
        Assert.Equal("Taylor Otwell:1", generated["label"]);
        generated.Increment(db, "foo");
        Assert.Equal("Taylor Otwell:2", generated["label"]);
        Assert.False(generated.IsDirty());
        generated["first_name"] = "Abigail";
        Assert.True(generated.Save(db));
        Assert.Equal("Abigail Otwell:2", generated["label"]);
        generated.DecrementEach(db, new Dictionary<string, int> { ["foo"] = 1 });
        Assert.Equal("Abigail Otwell:1", generated["label"]);
        Assert.False(generated.IsDirty());
        Assert.Equal(new[] { "Taylor Otwell:1", "Taylor Otwell:2", "Abigail Otwell:2", "Abigail Otwell:1" }, labels);
    }

    [Fact]
    public void ExtraCounterValueOverridesArithmeticAndDecimalsAndNullsFollowDatabaseArithmetic()
    {
        using var db = OpenDatabase();
        var counter = Model.Find<Counter>(db, 1)!;
        counter.Increment(db, "foo", 5, Data(("foo", 7)));
        Assert.Equal(7, counter["foo"]);
        Assert.Equal(7L, Model.Find<Counter>(db, 1)!["foo"]);
        counter.Increment(db, "foo", 0.25m);
        Assert.Equal(7.25m, counter["foo"]);
        Assert.Equal(7.25, Model.Find<Counter>(db, 1)!["foo"]);
        counter.Increment(db, "category");
        Assert.Equal(1L, counter["category"]);
        Assert.Null(Model.Find<Counter>(db, 1)!["category"]);
    }

    [Fact]
    public void CallerTransactionOwnsAtomicWritesAndRefreshes()
    {
        using var db = OpenDatabase();
        using var transaction = db.BeginTransaction();
        var counter = Model.Find<GeneratedCounter>(db, 1, transaction)!;
        counter.Increment(db, "foo", transaction: transaction);
        Assert.Equal("Taylor Otwell:3", counter["label"]);
        Assert.Equal(1, Model.Query<TimedCounter>(db, transaction).Where("id", 2).DecrementEach(new Dictionary<string, decimal> { ["bar"] = 2 }));
        transaction.Rollback();
        Assert.Equal(2L, Model.Find<Counter>(db, 1)!["foo"]);
        Assert.Equal(5L, Model.Find<Counter>(db, 2)!["bar"]);
    }

    [Fact]
    public void IncrementOrCreateUsesDefaultOnInsertAndStepAndExtrasOnExistingRecord()
    {
        using var db = OpenDatabase();
        var query = Model.Query<Counter>(db);
        var created = query.IncrementOrCreate(Data(("slug", "new")), defaultValue: 5, step: 2,
            extra: Data(("name", "New"), ("count", 999)));
        Assert.True(created.WasRecentlyCreated);
        Assert.Equal(5m, Convert.ToDecimal(created["count"], CultureInfo.InvariantCulture));
        Assert.Equal("New", created["name"]);
        var found = query.IncrementOrCreate(Data(("slug", "new")), defaultValue: 500, step: 2, extra: Data(("name", "Updated")));
        Assert.False(found.WasRecentlyCreated);
        Assert.Equal(7L, found["count"]);
        Assert.Equal(7L, Model.Find<Counter>(db, created.GetKey()!)!["count"]);
        Assert.Equal("Updated", found["name"]);
        Assert.True(found.IsDirty("name"));
        Assert.False(found.IsDirty("count"));
        Assert.DoesNotContain("where", query.QueryBuilder.ToSql());
        var defaulted = query.IncrementOrCreate(Data(("slug", "default")));
        Assert.Equal(1m, Convert.ToDecimal(defaulted["count"], CultureInfo.InvariantCulture));
    }

    [Fact]
    public void IncrementOrCreateRecoversRacingInsertBeforeAtomicIncrement()
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        events.Listen("eloquent.creating: " + typeof(Counter).FullName,
            _ => { Model.Query<Counter>(db).Create(Data(("slug", "race"), ("count", 10))); });
        var query = Model.Query<Counter>(db);
        query.EventDispatcher = events;
        var result = query.IncrementOrCreate(Data(("slug", "race")), step: 2);
        Assert.False(result.WasRecentlyCreated);
        Assert.Equal(12L, result["count"]);
        Assert.Equal(12L, Model.Find<Counter>(db, result.GetKey()!)!["count"]);
        Assert.Single(Model.Query<Counter>(db).Where("slug", "race").Get());
    }

    [Fact]
    public void IncrementOrCreateUsesRelationshipAttachmentAndCallerTransaction()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        using var transaction = db.BeginTransaction();
        var relation = user.BelongsToMany<Counter>(db, "counter_user", relatedPivotKey: "counter_id", transaction: transaction);
        var created = relation.IncrementOrCreate(Data(("slug", "related")), column: "foo", defaultValue: 4);
        Assert.True(created.WasRecentlyCreated);
        var found = relation.IncrementOrCreate(Data(("slug", "related")), column: "foo", step: 3);
        Assert.Equal(7L, found["foo"]);
        Assert.False(found.WasRecentlyCreated);
        Assert.Equal(2, relation.Get().Count);
        transaction.Rollback();
        Assert.Empty(Model.Query<Counter>(db).Where("slug", "related").Get());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [InlineData("not numeric")]
    public void InvalidAmountsFailBeforeUpdateEventOrDatabaseWrite(object? amount)
    {
        using var db = OpenDatabase();
        var model = Model.Find<Counter>(db, 1)!;
        var events = new EventDispatcher();
        events.Listen("eloquent.updating: " + typeof(Counter).FullName,
            _ => throw new InvalidOperationException("must validate before event"));
        model.EventDispatcher = events;
        Assert.Throws<ArgumentException>(() => model.IncrementEach(db, new Dictionary<string, object?> { ["foo"] = amount }));
        Assert.Equal(2L, model["foo"]);
        Assert.Equal(2L, Model.Find<Counter>(db, 1)!["foo"]);
        Assert.Throws<ArgumentException>(() => new Counter().IncrementEach(db, new Dictionary<string, object?> { ["foo"] = amount }));
    }

    private static Dictionary<string, object?> Data(params (string Key, object? Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value);

    private static void Execute(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        Execute(db, """
            CREATE TABLE counters (id INTEGER PRIMARY KEY, foo NUMERIC DEFAULT 0, bar INTEGER DEFAULT 5, slug TEXT UNIQUE, count INTEGER DEFAULT 0,
                name TEXT DEFAULT 'Original', category INTEGER, balance INTEGER DEFAULT 125, options TEXT,
                first_name TEXT DEFAULT 'Taylor', last_name TEXT DEFAULT 'Otwell',
                label TEXT GENERATED ALWAYS AS (first_name || ' ' || last_name || ':' || foo) VIRTUAL,
                created_at TEXT, updated_at TEXT DEFAULT 'old', touched_at INTEGER, deleted_at TEXT);
            INSERT INTO counters (foo) VALUES (2),(2);
            CREATE TABLE users (id INTEGER PRIMARY KEY);
            INSERT INTO users VALUES (1);
            CREATE TABLE counter_user (user_id INTEGER, counter_id INTEGER);
            INSERT INTO counter_user VALUES (1,1);
            """);
        return db;
    }
}
