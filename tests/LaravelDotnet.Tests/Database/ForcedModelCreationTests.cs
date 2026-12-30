using System.Data.Common;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// EloquentBelongsToManyTest::testForceCreateMethod/testForceCreateQuietlyMethod and
// Builder/HasOneOrMany forceCreate, createQuietly and forceCreateQuietly contracts.
public sealed class ForcedModelCreationTests
{
    private sealed class Owner : Model
    {
        public override string Table => "owners";
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private class Child : Model
    {
        public override string Table => "children";
        protected override IReadOnlyCollection<string> Fillable => ["name"];
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string> { ["votes"] = "integer" };
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["name"] = new(Set: value => ((string)value!).ToUpperInvariant())
        };
        protected override IReadOnlyCollection<string> Refreshes => ["label"];
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
        protected override IReadOnlyCollection<string> TouchedRelations => ["owner"];
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "owner" => BelongsTo<Owner>(connection, "owner_id", transaction: transaction, relationName: name),
            _ => base.BuildRelationship(name, connection, transaction)
        };
    }
    private sealed class FullyGuarded : Child { protected override IReadOnlyCollection<string> Fillable => []; }
    private sealed class CustomQuery(DbConnection connection) : ModelQuery<Child>(connection)
    {
        public int Creates { get; private set; }
        public int ForcedCreates { get; private set; }
        public override Child Create(IReadOnlyDictionary<string, object?> attributes)
        { Creates++; return base.Create(attributes); }
        public override Child ForceCreate(IReadOnlyDictionary<string, object?> attributes)
        { ForcedCreates++; return base.ForceCreate(attributes); }
    }

    [Fact]
    public void ForceCreateBypassesGuardsButKeepsSettersCastsEventsAndGeneratedRefreshes()
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        var observed = Observe<Child>(events);
        var query = Model.Query<Child>(db);
        query.EventDispatcher = events;
        var model = query.ForceCreate(Data(("name", "first"), ("secret", "allowed"), ("votes", "4")));
        Assert.True(model.Exists);
        Assert.Equal("FIRST", model["name"]);
        Assert.Equal("allowed", model["secret"]);
        Assert.Equal(4L, Convert.ToInt64(model["votes"]));
        Assert.Equal("FIRST!", model["label"]);
        Assert.Equal(new[] { "saving", "creating", "created", "saved" }, observed);
        Assert.False(model.IsDirty());
        var ordinary = query.Create(Data(("name", "ordinary"), ("secret", "blocked")));
        Assert.Null(ordinary["secret"]);
        Assert.Null(Model.Find<Child>(db, ordinary.GetKey()!)!["secret"]);
    }

    [Theory]
    [InlineData("many")]
    [InlineData("one")]
    [InlineData("morph-many")]
    [InlineData("morph-one")]
    public void RelationshipKeysOverrideForcedInputAndInverseReferencesRemainAvailable(string kind)
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        ModelQuery<Child> relation = kind switch
        {
            "many" => owner.HasMany<Child>(db, "owner_id").Inverse("owner"),
            "one" => owner.HasOne<Child>(db, "owner_id").Inverse("owner"),
            "morph-many" => owner.MorphMany<Child>(db, "subject").Inverse("owner"),
            "morph-one" => owner.MorphOne<Child>(db, "subject").Inverse("owner"),
            _ => throw new InvalidOperationException()
        };
        var model = relation.ForceCreate(Data(("name", "related"), ("secret", "allowed"),
            ("owner_id", 99), ("subject_id", 99), ("subject_type", "wrong")));
        Assert.Same(owner, model.GetRelation("owner"));
        Assert.Equal("allowed", model["secret"]);
        if (kind.StartsWith("morph", StringComparison.Ordinal))
        {
            Assert.Equal(1L, model["subject_id"]);
            Assert.Equal(owner.MorphClass, model["subject_type"]);
        }
        else Assert.Equal(1L, model["owner_id"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QuietQueryCreationPreservesGuardChoiceAndSuppressesOwnerEvents(bool force)
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        var events = new EventDispatcher();
        var childEvents = Observe<Child>(events);
        var parentEvents = Observe<Owner>(events);
        owner.EventDispatcher = events;
        var relation = owner.HasMany<Child>(db, "owner_id");
        var values = Data(("name", "quiet"), ("secret", "allowed"));
        var model = force ? relation.ForceCreateQuietly(values) : relation.CreateQuietly(values);
        Assert.True(model.Exists);
        Assert.Equal(force ? "allowed" : null, model["secret"]);
        Assert.Empty(childEvents);
        Assert.Empty(parentEvents);
        Assert.Equal("2026-03-26 00:00:00", Model.Find<Owner>(db, 1)!["updated_at"]);
        Assert.True(model.Save(db));
        Assert.Equal(new[] { "saving", "saved" }, childEvents);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForceCreateOnPivotQueriesAttachesValuesIncludingThroughBaseQueryReferences(bool quiet)
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        var events = new EventDispatcher();
        owner.EventDispatcher = events;
        var observed = Observe<FullyGuarded>(events);
        var relation = owner.BelongsToMany<FullyGuarded>(db, "child_owner", "owner_id", "child_id");
        var values = Data(("name", "pivot"), ("secret", "allowed"));
        var joining = Data(("flag", "custom"));
        var model = quiet ? relation.ForceCreateQuietly(values, joining) : relation.ForceCreate(values, joining);
        Assert.True(model.Exists);
        Assert.Equal("allowed", model["secret"]);
        Assert.Equal("custom", Assert.Single(new SqliteQueryBuilder("child_owner").Get(db))["flag"]);
        Assert.Equal(quiet ? 0 : 4, observed.Count);
        ModelQuery<FullyGuarded> asQuery = relation;
        Assert.True(asQuery.ForceCreateQuietly(Data(("name", "base-reference"))).Exists);
        Assert.Equal(2, new SqliteQueryBuilder("child_owner").Count(db));
        Assert.Throws<MassAssignmentException>(() => relation.Create(Data(("name", "guarded"))));
    }

    [Fact]
    public void BaseQueryQuietDispatchRetainsPivotAttachmentAndCustomCreationOverrides()
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        ModelQuery<Child> relation = owner.BelongsToMany<Child>(db, "child_owner", "owner_id", "child_id");
        Assert.True(relation.CreateQuietly(Data(("name", "pivot"))).Exists);
        Assert.Equal(1, new SqliteQueryBuilder("child_owner").Count(db));
        var custom = new CustomQuery(db);
        custom.CreateQuietly(Data(("name", "custom")));
        custom.ForceCreateQuietly(Data(("name", "forced"), ("secret", "yes")));
        Assert.Equal(1, custom.Creates);
        Assert.Equal(1, custom.ForcedCreates);
    }

    [Fact]
    public void ForceCreateCancellationReturnsUnsavedModelWithoutAttaching()
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        var events = new EventDispatcher();
        owner.EventDispatcher = events;
        events.Listen("eloquent.creating: " + typeof(FullyGuarded).FullName, _ => false);
        var relation = owner.BelongsToMany<FullyGuarded>(db, "child_owner", "owner_id", "child_id");
        var model = relation.ForceCreate(Data(("name", "cancelled"), ("secret", "yes")));
        Assert.False(model.Exists);
        Assert.Equal("yes", model["secret"]);
        Assert.Equal(0, new SqliteQueryBuilder("child_owner").Count(db));
    }

    [Fact]
    public void QuietFailureDoesNotLeakSuppressionIntoLaterCreates()
    {
        using var db = OpenDatabase();
        var query = Model.Query<Child>(db);
        var events = new EventDispatcher();
        var calls = 0;
        query.EventDispatcher = events;
        events.Listen("eloquent.creating: " + typeof(Child).FullName, _ => { calls++; return false; });
        Assert.Throws<SqliteException>(() => query.ForceCreateQuietly(Data(("secret", "no name"))));
        var model = query.ForceCreate(Data(("name", "cancelled")));
        Assert.False(model.Exists);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void ForcedCreationAndOwnerTouchingUseTheSuppliedTransaction()
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        using (var transaction = db.BeginTransaction())
        {
            var model = owner.HasMany<Child>(db, "owner_id", transaction: transaction)
                .ForceCreate(Data(("name", "transactional"), ("secret", "yes")));
            Assert.True(model.Exists);
            Assert.Equal("2026-03-26 00:00:00", Model.Find<Owner>(db, 1, transaction)!["updated_at"]);
            transaction.Rollback();
        }
        Assert.Equal(0, Model.Query<Child>(db).Count());
        Assert.Equal("2020-01-01 00:00:00", Model.Find<Owner>(db, 1)!["updated_at"]);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ForcedChildBatchesOverrideRelationshipKeysAndRetainGuardedAttributes(bool morph, bool quiet)
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        var events = new EventDispatcher();
        owner.EventDispatcher = events;
        var observed = Observe<Child>(events);
        HasOneOrManyRelation<Child> relation = morph ? owner.MorphMany<Child>(db, "subject") : owner.HasMany<Child>(db, "owner_id");
        relation.Inverse("owner");
        IReadOnlyDictionary<string, object?>[] records =
        [Data(("name", "first"), ("secret", "one"), ("owner_id", 99), ("subject_id", 99), ("subject_type", "wrong")),
            Data(("name", "second"), ("secret", "two"))];
        var models = quiet ? relation.ForceCreateManyQuietly(records) : relation.ForceCreateMany(records);
        Assert.Equal(new[] { "FIRST", "SECOND" }, models.Select(model => (string)model["name"]!));
        Assert.Equal(new[] { "one", "two" }, models.Select(model => (string)model["secret"]!));
        Assert.All(models, model =>
        {
            Assert.True(model.Exists);
            Assert.Same(owner, model.GetRelation("owner"));
            Assert.Equal(1L, model[morph ? "subject_id" : "owner_id"]);
            if (morph) Assert.Equal(owner.MorphClass, model["subject_type"]);
        });
        Assert.Equal(quiet ? 0 : 8, observed.Count);
        Assert.Equal(2, Model.Query<Child>(db).Count());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QuietSaveManyAssignsForeignKeysAndPreservesInputModels(bool morph)
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        var events = new EventDispatcher();
        owner.EventDispatcher = events;
        var observed = Observe<Child>(events);
        var parentObserved = Observe<Owner>(events);
        HasOneOrManyRelation<Child> relation = morph ? owner.MorphOne<Child>(db, "subject") : owner.HasOne<Child>(db, "owner_id");
        relation.Inverse("owner");
        var first = new Child(); first.ForceFill(Data(("name", "first"), ("owner_id", 99)));
        var second = new Child(); second.ForceFill(Data(("name", "second"), ("owner_id", 99)));
        var output = relation.SaveManyQuietly([first, second]);
        Assert.Same(first, output[0]);
        Assert.Same(second, output[1]);
        Assert.Equal(1L, first[morph ? "subject_id" : "owner_id"]);
        Assert.Equal(1L, second[morph ? "subject_id" : "owner_id"]);
        Assert.True(first.Exists);
        Assert.True(second.Exists);
        Assert.Empty(observed);
        Assert.Empty(parentObserved);
        Assert.True(first.Save(db));
        Assert.Equal(new[] { "saving", "saved" }, observed);
    }

    [Fact]
    public void GuardedQuietBatchesKeepNormalFillableRulesAndCancellationDoesNotStopForcedBatches()
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        var events = new EventDispatcher();
        owner.EventDispatcher = events;
        events.Listen("eloquent.creating: " + typeof(Child).FullName,
            context => Equals(((Model)context.Payload[0]!)["name"], "CANCELLED") ? false : null);
        var relation = owner.HasMany<Child>(db, "owner_id");
        var guarded = Assert.Single(relation.CreateManyQuietly([Data(("name", "normal"), ("secret", "blocked"))]));
        Assert.Null(guarded["secret"]);
        var forced = relation.ForceCreateMany([Data(("name", "cancelled")), Data(("name", "allowed"), ("secret", "yes"))]);
        Assert.False(forced[0].Exists);
        Assert.True(forced[1].Exists);
        Assert.Equal("yes", forced[1]["secret"]);
        Assert.Equal(2, Model.Query<Child>(db).Count());
    }

    [Fact]
    public void QuietBatchFailureRetainsEarlierWritesAndRestoresEventBehavior()
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        var events = new EventDispatcher();
        owner.EventDispatcher = events;
        var calls = 0;
        events.Listen("eloquent.creating: " + typeof(Child).FullName, _ => { calls++; return false; });
        var relation = owner.HasMany<Child>(db, "owner_id");
        Assert.Throws<SqliteException>(() => relation.ForceCreateManyQuietly([Data(("name", "first")), Data(("secret", "missing name"))]));
        Assert.Equal(1, Model.Query<Child>(db).Count());
        Assert.Equal(0, calls);
        Assert.False(relation.ForceCreate(Data(("name", "cancelled"))).Exists);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void QuietForcedBatchAndOwnerUpdatesRollBackInTheCallerTransaction()
    {
        using var db = OpenDatabase();
        var owner = Model.Find<Owner>(db, 1)!;
        using (var transaction = db.BeginTransaction())
        {
            var relation = owner.HasMany<Child>(db, "owner_id", transaction: transaction);
            Assert.True(Assert.Single(relation.ForceCreateManyQuietly([Data(("name", "transactional"))])).Exists);
            Assert.Equal("2026-03-26 00:00:00", Model.Find<Owner>(db, 1, transaction)!["updated_at"]);
            transaction.Rollback();
        }
        Assert.Equal(0, Model.Query<Child>(db).Count());
        Assert.Equal("2020-01-01 00:00:00", Model.Find<Owner>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void EmptyChildBatchesDoNotQueryOrTouchOwners()
    {
        using var db = new SqliteConnection();
        var owner = new Owner(); owner["id"] = 1;
        var relation = owner.HasMany<Child>(db, "owner_id");
        Assert.Empty(relation.CreateManyQuietly([]));
        Assert.Empty(relation.ForceCreateMany([]));
        Assert.Empty(relation.ForceCreateManyQuietly([]));
        Assert.Empty(relation.SaveManyQuietly([]));
    }

    private static List<string> Observe<T>(EventDispatcher events) where T : Model
    {
        var observed = new List<string>();
        foreach (var name in new[] { "saving", "creating", "created", "saved" })
            events.Listen("eloquent." + name + ": " + typeof(T).FullName, _ => { observed.Add(name); });
        return observed;
    }
    private static Dictionary<string, object?> Data(params (string Key, object? Value)[] values) => values.ToDictionary(pair => pair.Key, pair => pair.Value);
    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE owners (id INTEGER PRIMARY KEY, created_at TEXT, updated_at TEXT);
            INSERT INTO owners VALUES (1,'2020-01-01 00:00:00','2020-01-01 00:00:00');
            CREATE TABLE children (id INTEGER PRIMARY KEY, owner_id INTEGER, subject_id INTEGER, subject_type TEXT,
                name TEXT NOT NULL, secret TEXT, votes INTEGER, created_at TEXT, updated_at TEXT,
                label TEXT GENERATED ALWAYS AS (name || '!') STORED);
            CREATE TABLE child_owner (child_id INTEGER, owner_id INTEGER, flag TEXT);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
