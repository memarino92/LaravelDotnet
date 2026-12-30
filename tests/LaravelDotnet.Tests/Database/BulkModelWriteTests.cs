using System.Globalization;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentBuilderTest update/touch/delete-override contracts,
// DatabaseSoftDeletingScopeTest restore extension and SoftDeletingScope callbacks.
public sealed class BulkModelWriteTests
{
    private class User : Model
    {
        public override string Table => "users";
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["name"];
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["name"] = new(Set: value => ((string)value!).ToUpperInvariant())
        };
    }
    private sealed class PlainUser : User
    {
        public override bool UsesSoftDeletes => false;
        public override bool Timestamps => false;
    }
    private sealed class UntimedUser : User { public override bool Timestamps => false; }
    private sealed class NoUpdatedUser : User { public override string? UpdatedAtColumn => null; }
    private sealed class CustomUser : User
    {
        public override string DeletedAtColumn => "removed_on";
        public override string? UpdatedAtColumn => "touched_at";
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["touched_at"] = new(Set: value => DateTimeOffset.Parse((string)value!, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal).ToUnixTimeSeconds())
        };
    }
    private sealed class Country : Model { public override bool Timestamps => false; }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class Role : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public void UpdateWritesScopedRowsAndTimestampWithoutHydrationOrModelEventsOrFillRules()
    {
        using var inner = OpenDatabase();
        var loaded = Model.Find<User>(inner, 1)!;
        using var db = new CountingDbConnection(inner);
        var events = ThrowOnModelEvents<User>();
        var query = Model.Query<User>(db).WithHasMany<Post>("posts");
        query.EventDispatcher = events;
        var values = Data(("name", "lower case"), ("guarded", "written"));
        Assert.Equal(2, query.Update(values));
        Assert.Equal(0, db.ReaderCount);
        Assert.False(values.ContainsKey("updated_at"));
        Assert.Equal("Alice", loaded["name"]);
        var users = Model.Query<PlainUser>(inner).OrderBy("id").Get();
        Assert.Equal("lower case", users[0]["name"]);
        Assert.Equal("written", users[0]["guarded"]);
        Assert.Equal("2026-03-26 00:00:00", users[0]["updated_at"]);
        Assert.Equal("Bob", users[1]["name"]);
        Assert.Equal("old", users[1]["updated_at"]);
        Assert.Equal("lower case", users[2]["name"]);
    }

    [Fact]
    public void ExplicitTimestampValuesQualifiedColumnsAndDisabledTimestampsArePreserved()
    {
        using var db = OpenDatabase();
        Assert.Equal(1, Model.Query<User>(db).Where("id", 1).Update(Data(("name", "Changed"), ("updated_at", null))));
        Assert.Null(Model.Find<PlainUser>(db, 1)!["updated_at"]);
        Assert.Equal(1, Model.Query<User>(db).Where("id", 1).Update(Data(("users.name", "Qualified"), ("users.updated_at", "explicit"), ("updated_at", "ignored"))));
        Assert.Equal("Qualified", Model.Find<PlainUser>(db, 1)!["name"]);
        Assert.Equal("explicit", Model.Find<PlainUser>(db, 1)!["updated_at"]);
        Assert.Equal(1, Model.Query<UntimedUser>(db).Where("id", 3).Update(Data(("name", "Untimed"))));
        Assert.Equal("old", Model.Find<PlainUser>(db, 3)!["updated_at"]);
        Assert.Equal(1, Model.Query<NoUpdatedUser>(db).Where("id", 3).Update(Data(("name", "No updated"))));
        Assert.Equal("old", Model.Find<PlainUser>(db, 3)!["updated_at"]);
        Assert.Equal(1, Model.Query<User>(db).Where("id", 3).Update(Data()));
        Assert.Equal("2026-03-26 00:00:00", Model.Find<PlainUser>(db, 3)!["updated_at"]);
    }

    [Fact]
    public void UpdateHonorsOrderingAndLimitAndCustomTimestampSetter()
    {
        using var db = OpenDatabase();
        Assert.Equal(1, Model.Query<User>(db).OrderBy("id", "desc").Limit(1).Update(Data(("name", "Last"))));
        Assert.Equal("Alice", Model.Find<PlainUser>(db, 1)!["name"]);
        Assert.Equal("Last", Model.Find<PlainUser>(db, 3)!["name"]);
        Assert.Equal(1, Model.Query<CustomUser>(db).Where("id", 1).Update(Data(("name", "Custom"))));
        Assert.Equal(new DateTimeOffset(2026, 3, 26, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds(), Model.Find<PlainUser>(db, 1)!["touched_at"]);
        Assert.Equal("old", Model.Find<PlainUser>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void SoftDeleteWritesDeletedAndUpdatedColumnsAndRestoreRemovesDefaultScope()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var query = Model.Query<User>(db).Where("id", 1);
        query.EventDispatcher = ThrowOnModelEvents<User>();
        Assert.Equal(1, query.Delete());
        Assert.Equal(0, db.ReaderCount);
        var deleted = Model.Find<PlainUser>(inner, 1)!;
        Assert.Equal("2026-03-26 00:00:00", deleted["deleted_at"]);
        Assert.Equal(deleted["deleted_at"], deleted["updated_at"]);
        Assert.Equal(0, query.Delete());
        Assert.Equal(1, query.Restore());
        Assert.Null(Model.Find<PlainUser>(inner, 1)!["deleted_at"]);
        Assert.Equal(3, Model.Query<User>(inner).Restore()); // Includes live rows too.
        Assert.Equal(3, Model.Query<User>(inner).Count());
    }

    [Fact]
    public void OnlyTrashedRestoreRetainsExplicitPredicateAndWithTrashedDoesNotRemoveIt()
    {
        using var db = OpenDatabase();
        Assert.Equal(1, Model.Query<User>(db).OnlyTrashed().WithTrashed().Count());
        Assert.Equal(2, Model.Query<User>(db).WithoutTrashed().WithTrashed().Count());
        var query = Model.Query<User>(db).OnlyTrashed();
        Assert.Equal(1, query.Restore());
        Assert.Equal(0, query.Count());
        Assert.Equal("old", Model.Find<PlainUser>(db, 1)!["updated_at"]);
        Assert.Equal("2026-03-26 00:00:00", Model.Find<PlainUser>(db, 2)!["updated_at"]);
        Assert.Equal("old", Model.Find<PlainUser>(db, 3)!["updated_at"]);
    }

    [Fact]
    public void CustomDeletedColumnAndDisabledTimestampsWorkForDeleteAndRestore()
    {
        using var db = OpenDatabase();
        Assert.Equal(1, Model.Query<CustomUser>(db).Where("id", 1).Delete());
        var row = Model.Find<PlainUser>(db, 1)!;
        Assert.Equal("2026-03-26 00:00:00", row["removed_on"]);
        Assert.Null(row["deleted_at"]);
        Assert.Equal("old", row["updated_at"]);
        Assert.Equal(1, Model.Query<CustomUser>(db).OnlyTrashed().Restore());
        Assert.Null(Model.Find<PlainUser>(db, 1)!["removed_on"]);
        Assert.Equal(1, Model.Query<UntimedUser>(db).Where("id", 3).Delete());
        Assert.Equal("old", Model.Find<PlainUser>(db, 3)!["updated_at"]);
        Assert.Equal(1, Model.Query<UntimedUser>(db).OnlyTrashed().Where("id", 3).Restore());
        Assert.Equal("old", Model.Find<PlainUser>(db, 3)!["updated_at"]);
    }

    [Fact]
    public void ForceDeleteBypassesAutomaticScopesEvenAfterReadAndPreservesQueryState()
    {
        using var db = OpenDatabase();
        var query = Model.Query<User>(db).Where("id", "<=", 2);
        Assert.Equal(1, query.Count());
        var sql = query.QueryBuilder.ToSql();
        Assert.Equal(2, query.ForceDelete());
        Assert.Equal(sql, query.QueryBuilder.ToSql());
        Assert.Equal(3L, Assert.Single(Model.Query<PlainUser>(db).Get()).GetKey());
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public void ForceDeleteRetainsExplicitTrashedFilters(bool onlyTrashed, int expectedCount)
    {
        using var db = OpenDatabase();
        var query = Model.Query<User>(db);
        if (onlyTrashed) query.OnlyTrashed();
        else query.WithoutTrashed();
        Assert.Equal(expectedCount, query.ForceDelete());
        Assert.Equal(3 - expectedCount, Model.Query<PlainUser>(db).Count());
        if (onlyTrashed) Assert.Null(Model.Find<PlainUser>(db, 2));
        else Assert.Equal(2L, Assert.Single(Model.Query<PlainUser>(db).Get()).GetKey());
    }

    [Fact]
    public void PlainDeleteIsPhysicalAndLimitsAndFiltersApply()
    {
        using var db = OpenDatabase();
        Assert.Equal(1, Model.Query<PlainUser>(db).OrderBy("id", "desc").Limit(1).Delete());
        Assert.Null(Model.Find<PlainUser>(db, 3));
        Assert.Equal(2, Model.Query<PlainUser>(db).Count());
        Assert.Throws<InvalidOperationException>(() => Model.Query<PlainUser>(db).Restore());
        Assert.Equal(2, Model.Query<PlainUser>(db).Count());
    }

    [Fact]
    public void DeleteOverrideReceivesActualBuilderSurvivesCloneAndIsBypassedByForceDelete()
    {
        using var db = OpenDatabase();
        ModelQuery<User>? received = null;
        var query = Model.Query<User>(db).OnDelete(builder => { received = builder; return 37; });
        Assert.Equal(37, query.Delete());
        Assert.Same(query, received);
        var clone = query.Clone().Where("id", 1);
        Assert.Equal(37, clone.Delete());
        Assert.Same(clone, received);
        clone.OnDelete(_ => 42);
        Assert.Equal(42, clone.Delete());
        Assert.Equal(37, query.Delete());
        Assert.Equal(1, clone.ForceDelete());
        Assert.Equal(2, Model.Query<PlainUser>(db).Count());
        Assert.Throws<ArgumentNullException>(() => query.OnDelete(null!));
    }

    [Fact]
    public void JoinedPivotWritesAffectRelatedRowsAndRetainAttachments()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var roles = user.BelongsToMany<Role>(db, "role_user");
        Assert.Equal(1, roles.Update(Data(("roles.name", "Changed"))));
        Assert.Equal("Changed", Model.Find<Role>(db, 1)!["name"]);
        Assert.Equal(1, roles.Delete());
        Assert.Equal(0, roles.Count());
        Assert.Equal(2, roles.Restore());
        Assert.Equal(2, roles.ForceDelete());
        Assert.Equal(1, Model.Query<Role>(db).WithTrashed().Count());
        Assert.Equal(3, new SqliteQueryBuilder("role_user").Count(db));
    }

    [Fact]
    public void ThroughWritesRespectParentScopeAndForceDeleteBypassesAutomaticThroughScope()
    {
        using var db = OpenDatabase();
        var country = Model.Find<Country>(db, 1)!;
        var posts = country.HasManyThrough<Post, User>(db);
        Assert.Equal(1, posts.Update(Data(("posts.title", "Changed"))));
        Assert.Equal("Changed", Model.Find<Post>(db, 1)!["title"]);
        Assert.Equal("Hidden parent", Model.Find<Post>(db, 3)!["title"]);
        Assert.Equal(1, posts.Delete());
        Assert.Equal(2, posts.Restore());
        Assert.Equal(2, posts.Count());
        Assert.Equal(3, posts.ForceDelete());
        Assert.Equal(4L, Assert.Single(Model.Query<Post>(db).WithTrashed().Get()).GetKey());
    }

    [Fact]
    public void TouchSupportsDefaultExplicitMultipleAndDisabledTimestampColumns()
    {
        using var db = OpenDatabase();
        Assert.Equal(2, Model.Query<User>(db).Touch());
        Assert.Equal("2026-03-26 00:00:00", Model.Find<PlainUser>(db, 1)!["updated_at"]);
        Assert.Equal("old", Model.Find<PlainUser>(db, 2)!["updated_at"]);
        Assert.Null(Model.Query<PlainUser>(db).Touch());
        Assert.Null(Model.Query<NoUpdatedUser>(db).Touch());
        Assert.Null(Model.Query<PlainUser>(db).Touch(Array.Empty<string>()));
        Assert.Equal(3, Model.Query<PlainUser>(db).Touch("published_at"));
        Assert.Equal(3, Model.Query<PlainUser>(db).Touch(new[] { "verified_at", "published_at", "verified_at" }));
        var row = Model.Find<PlainUser>(db, 2)!;
        Assert.Equal("2026-03-26 00:00:00", row["published_at"]);
        Assert.Equal(row["published_at"], row["verified_at"]);
        Assert.Equal("old", row["updated_at"]);
        Assert.Throws<ArgumentException>(() => Model.Query<User>(db).Touch(""));
        Assert.Throws<ArgumentNullException>(() => Model.Query<User>(db).Touch((IEnumerable<string>)null!));
    }

    [Fact]
    public void TouchBypassesTimestampSetterAndDoesNotAddUnrequestedUpdatedAt()
    {
        using var db = OpenDatabase();
        var query = Model.Query<CustomUser>(db).Where("id", 1);
        Assert.Equal(1, query.Touch());
        Assert.Equal("2026-03-26 00:00:00", Model.Find<PlainUser>(db, 1)!["touched_at"]);
        Assert.Equal(1, query.Touch("published_at"));
        Assert.Equal("old", Model.Find<PlainUser>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void CallerTransactionOwnsBulkWritesDeletesRestoresAndTouch()
    {
        using var db = OpenDatabase();
        using var transaction = db.BeginTransaction();
        Assert.Equal(1, Model.Query<User>(db, transaction).Where("id", 1).Update(Data(("name", "Changed"))));
        Assert.Equal(1, Model.Query<User>(db, transaction).Where("id", 1).Delete());
        Assert.Equal(2, Model.Query<User>(db, transaction).OnlyTrashed().Restore());
        Assert.Equal(1, Model.Query<PlainUser>(db, transaction).Where("id", 3).Touch("published_at"));
        Assert.Equal(1, Model.Query<User>(db, transaction).Where("id", 3).ForceDelete());
        transaction.Rollback();
        Assert.Equal("Alice", Model.Find<PlainUser>(db, 1)!["name"]);
        Assert.Equal(3, Model.Query<PlainUser>(db).Count());
        Assert.True(Model.Query<User>(db).OnlyTrashed().Find(2)!.Trashed());
        Assert.Null(Model.Find<PlainUser>(db, 3)!["published_at"]);
    }

    private static EventDispatcher ThrowOnModelEvents<TModel>() where TModel : Model
    {
        var events = new EventDispatcher();
        foreach (var name in new[] { "retrieved", "saving", "saved", "updating", "updated", "deleting", "deleted", "restoring", "restored" })
            events.Listen("eloquent." + name + ": " + typeof(TModel).FullName, _ => throw new InvalidOperationException("Bulk writes must not fire model events"));
        return events;
    }

    private static Dictionary<string, object?> Data(params (string Key, object? Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value);

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE countries (id INTEGER PRIMARY KEY);
            INSERT INTO countries VALUES (1),(2);
            CREATE TABLE users (id INTEGER PRIMARY KEY, country_id INTEGER, name TEXT, guarded TEXT,
                updated_at TEXT DEFAULT 'old', deleted_at TEXT, removed_on TEXT, touched_at INTEGER,
                published_at TEXT, verified_at TEXT);
            INSERT INTO users (id,country_id,name,deleted_at) VALUES (1,1,'Alice',NULL),(2,1,'Bob','2020-01-01'),(3,2,'Carol',NULL);
            CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, title TEXT, deleted_at TEXT);
            INSERT INTO posts VALUES (1,1,'First',NULL),(2,1,'Deleted','2020-01-01'),(3,2,'Hidden parent',NULL),(4,3,'Other country',NULL);
            CREATE TABLE roles (id INTEGER PRIMARY KEY, name TEXT, deleted_at TEXT);
            INSERT INTO roles VALUES (1,'Editor',NULL),(2,'Admin','2020-01-01'),(3,'Other',NULL);
            CREATE TABLE role_user (user_id INTEGER, role_id INTEGER);
            INSERT INTO role_user VALUES (1,1),(1,2),(3,3);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
