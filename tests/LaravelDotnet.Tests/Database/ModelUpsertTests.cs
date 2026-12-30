using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentBuilderTest::testUpsert, DatabaseEloquentIntegrationTest child/morph
// upserts and EloquentUniqueStringPrimaryKeysTest::testUpsertWithUuidPrimaryKey.
public sealed class ModelUpsertTests
{
    private class User : Model
    {
        public override string Table => "users";
        protected override IReadOnlyCollection<string> Fillable => ["email", "name"];
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["name"] = new(Set: value => ((string)value!).ToUpperInvariant())
        };
        public override string MorphClass => "user";
    }
    private sealed class NoTimestampUser : User { public override bool Timestamps => false; }
    private sealed class NoCreatedUser : User { public override string? CreatedAtColumn => null; }
    private sealed class NoUpdatedUser : User { public override string? UpdatedAtColumn => null; }
    private sealed class SoftUser : User { public override bool UsesSoftDeletes => true; }
    private sealed class CustomTimestampUser : User
    {
        public override string? CreatedAtColumn => "created_on";
        public override string? UpdatedAtColumn => "modified_on";
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["modified_on"] = new(Set: _ => throw new InvalidOperationException("Upsert must not run timestamp setters"))
        };
    }
    private sealed class GeneratedUser : User
    {
        private static int sequence;
        public static int Calls => sequence;
        public static void Reset() => sequence = 0;
        public override string Table => "generated_users";
        public override string KeyName => "uuid";
        public override bool Incrementing => false;
        public override bool UsesUniqueIds => true;
        public override IReadOnlyCollection<string> UniqueIds => ["uuid", "public_token"];
        public override string? NewUniqueId() => "generated-" + Interlocked.Increment(ref sequence);
    }
    private sealed class Post : Model { public override bool Timestamps => false; }
    private sealed class Photo : Model { public override bool Timestamps => false; }
    private sealed class Tag : Model { public override bool Timestamps => false; }
    private sealed class Catalog : Model
    {
        public override bool Timestamps => false;
        public override string KeyName => "code";
        public override bool Incrementing => false;
    }

    [Fact]
    public void BulkUpsertInfersOriginalColumnsAndPreservesCreatedAtOnConflict()
    {
        using var db = OpenDatabase();
        var first = Data(("email", "foo"), ("name", "changed"), ("note", "replacement"));
        var second = Data(("note", "new note"), ("name", "new"), ("email", "baz"));
        Assert.Equal(2, Model.Query<User>(db).Upsert(new[] { first, second }, new[] { "email" }));
        var existing = Model.Find<User>(db, 1)!;
        Assert.Equal("changed", existing["name"]);
        Assert.Equal("replacement", existing["note"]);
        Assert.Equal("2020-created", existing["created_at"]);
        Assert.Equal("2026-03-26 00:00:00", existing["updated_at"]);
        var created = Model.Query<User>(db).Where("email", "baz").First()!;
        Assert.Equal(created["created_at"], created["updated_at"]);
        Assert.Equal("2026-03-26 00:00:00", created["created_at"]);
        Assert.Equal(3, Model.Query<User>(db).Count());
        Assert.Equal(3, first.Count);
        Assert.Equal(3, second.Count);
        Assert.False(first.ContainsKey("updated_at"));
    }

    [Fact]
    public void ExplicitUpdateColumnsStillIncludeUpdatedAtAndDoNotMutateInputList()
    {
        using var db = OpenDatabase();
        var columns = new List<string> { "name" };
        Assert.Equal(1, Model.Query<User>(db).Upsert(Data(("email", "foo"), ("name", "Changed"), ("note", "ignored")), "email", columns));
        var user = Model.Find<User>(db, 1)!;
        Assert.Equal("Changed", user["name"]);
        Assert.Equal("keep", user["note"]);
        Assert.Equal("2020-created", user["created_at"]);
        Assert.Equal("2026-03-26 00:00:00", user["updated_at"]);
        Assert.Equal(new[] { "name" }, columns);
    }

    [Fact]
    public void ExplicitTimestampValuesIncludingNullOverrideDefaults()
    {
        using var db = OpenDatabase();
        Assert.Equal(1, Model.Query<User>(db).Upsert(Data(("email", "foo"), ("name", "Changed"),
            ("created_at", "explicit created"), ("updated_at", null)), "email"));
        Assert.Equal("explicit created", Model.Find<User>(db, 1)!["created_at"]); // Explicitly supplied: inferred as an update column.
        Assert.Null(Model.Find<User>(db, 1)!["updated_at"]);
        Assert.Equal(1, Model.Query<User>(db).Upsert(Data(("email", "new"), ("name", "New"), ("created_at", null), ("updated_at", "explicit updated")), "email"));
        var created = Model.Query<User>(db).Where("email", "new").First()!;
        Assert.Null(created["created_at"]);
        Assert.Equal("explicit updated", created["updated_at"]);
    }

    [Fact]
    public void EmptyUpdateListUpdatesOnlyTimestampWhenEnabledAndBecomesPlainInsertOtherwise()
    {
        using var db = OpenDatabase();
        Assert.Equal(1, Model.Query<User>(db).Upsert(Data(("email", "foo"), ("name", "Ignored")), "email", []));
        Assert.Equal("Original", Model.Find<User>(db, 1)!["name"]);
        Assert.Equal("2026-03-26 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
        Assert.Throws<SqliteException>(() => Model.Query<NoTimestampUser>(db).Upsert(Data(("email", "foo"), ("name", "Ignored")), "email", []));
        Assert.Equal(1, Model.Query<NoTimestampUser>(db).Upsert(new[] { Data(("email", "new one")), Data(("email", "new two")) }, "email", []));
        Assert.Equal(4, Model.Query<User>(db).Count());
    }

    [Fact]
    public void DisabledAndMissingTimestampColumnsAreRespected()
    {
        using var db = OpenDatabase();
        Model.Query<NoTimestampUser>(db).Upsert(Data(("email", "foo"), ("name", "Untimed")), "email");
        Assert.Equal("2020-updated", Model.Find<User>(db, 1)!["updated_at"]);
        Model.Query<NoCreatedUser>(db).Upsert(Data(("email", "no created"), ("name", "New")), "email");
        var noCreated = Model.Query<User>(db).Where("email", "no created").First()!;
        Assert.Null(noCreated["created_at"]);
        Assert.Equal("2026-03-26 00:00:00", noCreated["updated_at"]);
        Model.Query<NoUpdatedUser>(db).Upsert(Data(("email", "no updated"), ("name", "New")), "email");
        var noUpdated = Model.Query<User>(db).Where("email", "no updated").First()!;
        Assert.Equal("2026-03-26 00:00:00", noUpdated["created_at"]);
        Assert.Null(noUpdated["updated_at"]);
    }

    [Fact]
    public void CustomTimestampNamesBypassSettersAndOtherModelFillRulesAndEvents()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var query = Model.Query<CustomTimestampUser>(db);
        var events = new EventDispatcher();
        foreach (var name in new[] { "creating", "created", "saving", "saved", "updating", "updated", "retrieved" })
            events.Listen("eloquent." + name + ": " + typeof(CustomTimestampUser).FullName, _ => throw new InvalidOperationException("Bulk operation"));
        query.EventDispatcher = events;
        Assert.Equal(1, query.Upsert(Data(("email", "custom"), ("name", "lower"), ("note", "guarded")), "email"));
        Assert.Equal(0, db.ReaderCount);
        var user = Model.Query<User>(inner).Where("email", "custom").First()!;
        Assert.Equal("lower", user["name"]);
        Assert.Equal("guarded", user["note"]);
        Assert.Equal("2026-03-26 00:00:00", user["created_on"]);
        Assert.Equal(user["created_on"], user["modified_on"]);
        Assert.Null(user["created_at"]);
        Assert.Null(user["updated_at"]);
    }

    [Fact]
    public void WhereScopesAndLimitsDoNotRestrictUpsertConflicts()
    {
        using var db = OpenDatabase();
        var query = Model.Query<SoftUser>(db).Where("id", -1).OnlyTrashed().Limit(0);
        Assert.Equal(1, query.Upsert(Data(("email", "foo"), ("name", "Changed")), "email"));
        Assert.Equal("Changed", Model.Find<User>(db, 1)!["name"]);
        Assert.Equal(1, query.Upsert(Data(("email", "new"), ("name", "New")), "email"));
        Assert.Equal(3, Model.Query<User>(db).Count());
    }

    [Fact]
    public void EmptyBatchAndSingleRowDoNothingAndBatchIsEnumeratedOnce()
    {
        using var db = OpenDatabase();
        var query = Model.Query<User>(db);
        Assert.Equal(0, query.Upsert(Array.Empty<Dictionary<string, object?>>(), Array.Empty<string>()));
        Assert.Equal(0, query.Upsert(Data(), Array.Empty<string>()));
        var enumerations = 0;
        IEnumerable<IReadOnlyDictionary<string, object?>> Rows()
        {
            if (++enumerations > 1) throw new InvalidOperationException("Repeated enumeration");
            yield return Data(("email", "first"), ("name", "First"));
            yield return Data(("email", "second"), ("name", "Second"));
        }
        Assert.Equal(2, query.Upsert(Rows(), "email"));
        Assert.Equal(1, enumerations);
        Assert.Throws<ArgumentException>(() => query.Upsert(Data(("email", "invalid")), Array.Empty<string>()));
    }

    [Fact]
    public void HasManyAndHasOneUpsertFillParentKeyEvenWhenCallerSuppliesAnother()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var first = Data(("title", "first"), ("user_id", 999));
        var second = Data(("title", "second"));
        Assert.Equal(2, user.HasMany<Post>(db).Upsert(new[] { first, second }, "title", ["title"]));
        Assert.Equal(999, first["user_id"]);
        Assert.False(second.ContainsKey("user_id"));
        Assert.Equal(1, user.HasMany<Post>(db).Upsert(Data(("title", "second")), ["title"], ["title"]));
        var posts = Model.Query<Post>(db).OrderBy("id").Get();
        Assert.Equal(new object?[] { "first", "second" }, posts.Select(post => post["title"]));
        Assert.All(posts, post => Assert.Equal(1L, post["user_id"]));
        new SqliteQueryBuilder("posts").Insert(db, Data(("title", "outside"), ("user_id", 2)));
        user.HasOne<Post>(db).Upsert(Data(("title", "outside")), "title");
        Assert.Equal(1L, Model.Query<Post>(db).Where("title", "outside").First()!["user_id"]);
    }

    [Fact]
    public void MorphManyAndMorphOneUpsertOverrideBothMorphColumns()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var first = Data(("name", "first"), ("imageable_id", 999), ("imageable_type", "wrong"));
        Assert.Equal(2, user.MorphMany<Photo>(db, "imageable").Upsert(new[] { first, Data(("name", "second")) }, ["name"], ["name"]));
        Assert.Equal(1, user.MorphOne<Photo>(db, "imageable").Upsert(Data(("name", "second")), "name", ["name"]));
        Assert.Equal("wrong", first["imageable_type"]);
        Assert.Equal(999, first["imageable_id"]);
        Assert.All(Model.Query<Photo>(db).Get(), photo =>
        {
            Assert.Equal(1L, photo["imageable_id"]);
            Assert.Equal("user", photo["imageable_type"]);
        });
    }

    [Fact]
    public void PivotUpsertWritesRelatedModelsWithoutAttachingThem()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var relation = user.BelongsToMany<Tag>(db, "tag_user");
        Assert.Equal(1, relation.Upsert(Data(("name", "new tag")), "name"));
        Assert.Equal(1, Model.Query<Tag>(db).Count());
        Assert.Equal(0, relation.Count());
        Assert.Equal(0, new SqliteQueryBuilder("tag_user").Count(db));
    }

    [Fact]
    public void GeneratedIdsAreAddedForEachMissingColumnAndExcludedFromDefaultConflictUpdates()
    {
        using var db = OpenDatabase();
        GeneratedUser.Reset();
        var query = Model.Query<GeneratedUser>(db);
        Assert.Equal(2, query.Upsert(new[] { Data(("email", "one"), ("name", "One")), Data(("email", "two"), ("name", "Two")) }, "email"));
        var first = query.Clone().Where("email", "one").First()!;
        Assert.Equal("generated-1", first.GetKey());
        Assert.Equal("generated-3", first["public_token"]);
        Assert.Equal(4, GeneratedUser.Calls);
        Assert.Equal(1, query.Upsert(Data(("email", "one"), ("name", "Changed")), "email"));
        var updated = query.Clone().Where("email", "one").First()!;
        Assert.Equal(first.GetKey(), updated.GetKey());
        Assert.Equal(first["public_token"], updated["public_token"]);
        Assert.Equal("Changed", updated["name"]);
        Assert.Equal(2, query.Count());
        Assert.Equal(6, GeneratedUser.Calls);
        Assert.Equal(1, query.Upsert(Data(("email", "one"), ("name", "Explicit"), ("uuid", "explicit"), ("public_token", "explicit token")), "email"));
        Assert.NotNull(Model.Find<GeneratedUser>(db, "explicit"));
        Assert.Null(Model.Find<GeneratedUser>(db, "generated-1"));
    }

    [Fact]
    public void UpsertPreservesExplicitNullIdsWhileSaveGeneratesEmptyIdsBeforeCreatingEvent()
    {
        using var db = OpenDatabase();
        GeneratedUser.Reset();
        Assert.Throws<SqliteException>(() => Model.Query<GeneratedUser>(db).Upsert(Data(("email", "null"), ("uuid", null), ("public_token", "supplied")), "email"));
        Assert.Equal(0, GeneratedUser.Calls);
        var model = new GeneratedUser();
        model["email"] = "saved";
        model["uuid"] = "0";
        model["public_token"] = "";
        var events = new EventDispatcher();
        events.Listen("eloquent.creating: " + typeof(GeneratedUser).FullName, _ =>
        {
            Assert.Equal("generated-1", model.GetKey());
            Assert.Equal("generated-2", model["public_token"]);
        });
        model.EventDispatcher = events;
        Assert.True(model.Save(db));
        Assert.Equal(2, GeneratedUser.Calls);
        Assert.True(model.Save(db));
        Assert.Equal(2, GeneratedUser.Calls);
        Assert.Equal("generated-1", Model.Query<GeneratedUser>(db).First()!.GetKey());
    }

    [Fact]
    public void ExplicitIdsArePreservedForNormalSaveAndMultipleColumnsCanBeFilledManually()
    {
        using var db = OpenDatabase();
        GeneratedUser.Reset();
        var model = new GeneratedUser();
        model.ForceFill(Data(("uuid", "explicit"), ("public_token", "token"), ("email", "saved")));
        Assert.True(model.Save(db));
        Assert.Equal(0, GeneratedUser.Calls);
        var another = new GeneratedUser();
        Assert.Same(another, another.SetUniqueIds());
        Assert.Equal("generated-1", another.GetKey());
        Assert.Equal("generated-2", another["public_token"]);
        Assert.Equal(2, GeneratedUser.Calls);
    }

    [Fact]
    public void CustomStringKeyAndCompositeConflictTargetsAreSupported()
    {
        using var db = OpenDatabase();
        Assert.Equal(2, Model.Query<Catalog>(db).Upsert(new[] { Data(("code", "a"), ("locale", "en"), ("name", "A")), Data(("code", "b"), ("locale", "fr"), ("name", "B")) }, ["code", "locale"]));
        Assert.Equal(1, Model.Query<Catalog>(db).Upsert(Data(("code", "a"), ("locale", "en"), ("name", "Changed")), ["code", "locale"], ["name"]));
        Assert.Equal("Changed", Model.Find<Catalog>(db, "a")!["name"]);
        Assert.Equal("B", Model.Find<Catalog>(db, "b")!["name"]);
    }

    [Fact]
    public void UpsertsUseCallerTransactionAndFailureLeavesNoPartialBatch()
    {
        using var db = OpenDatabase();
        using (var transaction = db.BeginTransaction())
        {
            Assert.Equal(2, Model.Query<User>(db, transaction).Upsert(new[] { Data(("email", "foo"), ("name", "Changed")), Data(("email", "new"), ("name", "New")) }, "email"));
            transaction.Rollback();
        }
        Assert.Equal("Original", Model.Find<User>(db, 1)!["name"]);
        Assert.Equal(2, Model.Query<User>(db).Count());
        Assert.Throws<SqliteException>(() => Model.Query<User>(db).Upsert(new[] { Data(("email", "would insert"), ("name", "Valid")), Data(("email", null), ("name", "Invalid")) }, "email"));
        Assert.Equal(2, Model.Query<User>(db).Count());
    }

    private static Dictionary<string, object?> Data(params (string Key, object? Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value);

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, email TEXT UNIQUE NOT NULL, name TEXT, note TEXT,
                created_at TEXT, updated_at TEXT, created_on TEXT, modified_on TEXT, deleted_at TEXT);
            INSERT INTO users VALUES (1,'foo','Original','keep','2020-created','2020-updated',NULL,NULL,NULL),
                (2,'bar','Second','keep two','2020-created','2020-updated',NULL,NULL,'2020-deleted');
            CREATE TABLE generated_users (uuid TEXT PRIMARY KEY NOT NULL, public_token TEXT UNIQUE NOT NULL,
                email TEXT UNIQUE NOT NULL, name TEXT, created_at TEXT, updated_at TEXT);
            CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, title TEXT UNIQUE);
            CREATE TABLE photos (id INTEGER PRIMARY KEY, name TEXT UNIQUE, imageable_id INTEGER, imageable_type TEXT);
            CREATE TABLE tags (id INTEGER PRIMARY KEY, name TEXT UNIQUE);
            CREATE TABLE tag_user (user_id INTEGER, tag_id INTEGER);
            CREATE TABLE catalogs (code TEXT PRIMARY KEY, locale TEXT, name TEXT, UNIQUE(code,locale));
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
