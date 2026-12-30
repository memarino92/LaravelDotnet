using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentSoftDeletesIntegrationTest restoration helpers and
// EloquentRelationRestoreOrCreateTest (HasMany, through and pivot cases).
public sealed class RestorationHelpersTests
{
    private sealed class Country : Model { public override bool Timestamps => false; }
    private sealed class User : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        public override string MorphClass => "user";
    }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["title"];
    }
    private sealed class Comment : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["body"];
    }
    private sealed class Role : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["name", "kind"];
    }
    private sealed class Record : Model
    {
        public override bool UsesSoftDeletes => true;
        public override string DeletedAtColumn => "removed_on";
        public override string KeyName => "uuid";
        public override bool Incrementing => false;
        protected override IReadOnlyCollection<string> Fillable => ["uuid", "email", "name"];
        protected override DateTimeOffset FreshTimestamp() => new(2023, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class Plain : Model { public override bool Timestamps => false; }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoresExistingCustomKeyAndDeletedColumnWithoutReplacingValues(bool createFirst)
    {
        using var db = OpenDatabase();
        Execute(db, "INSERT INTO records VALUES ('old','old@example.com','Original','2022-12-31','2022-01-01','2022-12-31')");
        var query = Model.Query<Record>(db);
        var values = Data(("uuid", "new"), ("name", "Ignored"));
        var restored = createFirst
            ? query.CreateOrRestore(Data(("email", "old@example.com")), values)
            : query.RestoreOrCreate(Data(("email", "old@example.com")), values);
        Assert.Equal("old", restored.GetKey());
        Assert.Equal("Original", restored["name"]);
        Assert.False(restored.Trashed());
        Assert.False(restored.WasRecentlyCreated);
        Assert.False(restored.IsDirty());
        var fresh = Model.Find<Record>(db, "old")!;
        Assert.False(fresh.Trashed());
        Assert.Equal("2022-01-01", fresh.GetAttributes()["created_at"]);
        Assert.Equal("2023-01-01 00:00:00", fresh.GetAttributes()["updated_at"]);
        Assert.Equal(1, Model.Query<Record>(db).WithTrashed().Count());
        var created = createFirst
            ? query.CreateOrRestore(Data(("email", "new@example.com")), Data(("uuid", "new"), ("name", "New")))
            : query.RestoreOrCreate(Data(("email", "new@example.com")), Data(("uuid", "new"), ("name", "New")));
        Assert.True(created.WasRecentlyCreated);
        Assert.False(created.Trashed());
        Assert.Equal(2, Model.Query<Record>(db).Count());
    }

    [Fact]
    public void RestoreFirstLeavesBuilderIncludingTrashedRowsAndOnlyEvaluatesFactoryOnCreation()
    {
        using var db = OpenDatabase();
        Execute(db, "INSERT INTO records (uuid,email,removed_on) VALUES ('one','one@example.com','2022-01-01'),('two','two@example.com','2022-01-01')");
        var query = Model.Query<Record>(db).OnlyTrashed();
        var restored = query.RestoreOrCreate(Data(("email", "one@example.com")), () => throw new InvalidOperationException("unused"));
        Assert.False(restored.Trashed());
        Assert.Equal(2, query.Get().Count);
        Assert.True(Model.Query<Record>(db).OnlyTrashed().Find("two")!.Trashed());
        var calls = 0;
        var created = query.RestoreOrCreate(Data(("email", "three@example.com")), () =>
        {
            calls++;
            return Data(("uuid", "three"));
        });
        Assert.Equal(1, calls);
        Assert.True(created.WasRecentlyCreated);
        Assert.Equal("three", created.GetKey());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestorationEventsRunForNewAndExistingModelsAndMayCancel(bool cancel)
    {
        using var db = OpenDatabase();
        Execute(db, "INSERT INTO records (uuid,email,removed_on) VALUES ('one','one@example.com','2022-01-01')");
        var events = new EventDispatcher();
        var observed = new List<string>();
        events.Listen("eloquent.restoring: " + typeof(Record).FullName, _ =>
        {
            observed.Add("restoring");
            return cancel ? false : null;
        });
        events.Listen("eloquent.restored: " + typeof(Record).FullName, _ => { observed.Add("restored"); });
        var query = Model.Query<Record>(db);
        query.EventDispatcher = events;
        var restored = query.RestoreOrCreate(Data(("email", "one@example.com")));
        Assert.Same(events, restored.EventDispatcher);
        Assert.Equal(cancel, restored.Trashed());
        Assert.Equal(cancel, Model.Query<Record>(db).WithTrashed().Find("one")!.Trashed());
        Assert.Equal(cancel ? new[] { "restoring" } : new[] { "restoring", "restored" }, observed);
        observed.Clear();
        var created = query.RestoreOrCreate(Data(("email", "new@example.com")), Data(("uuid", "new")));
        Assert.True(created.WasRecentlyCreated);
        Assert.False(created.Trashed());
        Assert.Equal(cancel ? new[] { "restoring" } : new[] { "restoring", "restored" }, observed);
    }

    [Fact]
    public void CancelledSaveReturnsModelWithoutReportingRestoreAsSuccessful()
    {
        using var db = OpenDatabase();
        Execute(db, "INSERT INTO records (uuid,email,removed_on) VALUES ('one','one@example.com','2022-01-01')");
        var events = new EventDispatcher();
        var restoredEvents = 0;
        events.Listen("eloquent.saving: " + typeof(Record).FullName, _ => false);
        events.Listen("eloquent.restored: " + typeof(Record).FullName, _ => { restoredEvents++; });
        var query = Model.Query<Record>(db);
        query.EventDispatcher = events;
        var model = query.RestoreOrCreate(Data(("email", "one@example.com")));
        Assert.False(model.Trashed());
        Assert.True(model.IsDirty("removed_on"));
        Assert.Equal(0, restoredEvents);
        Assert.True(Model.Query<Record>(db).WithTrashed().Find("one")!.Trashed());
    }

    [Fact]
    public void HasManyRestoresOnlyItsParentAndCreatesMissingChild()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var other = Model.Find<User>(db, 2)!;
        var post = user.HasMany<Post>(db).Create(Data(("title", "Draft")));
        post.Delete(db);
        other.HasMany<Post>(db).Create(Data(("title", "Draft"))).Delete(db);
        var restored = user.HasMany<Post>(db).RestoreOrCreate(Data(("title", "Draft")));
        Assert.Equal(post.GetKey(), restored.GetKey());
        Assert.False(restored.Trashed());
        Assert.Single(other.HasMany<Post>(db).OnlyTrashed().Get());
        var created = user.HasMany<Post>(db).RestoreOrCreate(Data(("title", "Published")));
        Assert.Equal(1L, created["user_id"]);
        Assert.True(created.WasRecentlyCreated);
        Assert.Equal(1L, Model.Find<Post>(db, created.GetKey()!)!["user_id"]);
        var createFirst = user.HasMany<Post>(db).CreateOrRestore(Data(("title", "Draft")));
        Assert.True(createFirst.WasRecentlyCreated); // No unique title constraint: insertion wins.
        Assert.NotEqual(post.GetKey(), createFirst.GetKey());
    }

    [Fact]
    public void ThroughRelationshipsRestoreOnlyMatchingGraphAndPreserveIntermediateScope()
    {
        using var db = OpenDatabase();
        Execute(db, "INSERT INTO posts (user_id,title,deleted_at) VALUES (1,'Draft','2022-01-01'),(2,'Other','2022-01-01'); " +
            "INSERT INTO comments (user_id,body,deleted_at) VALUES (1,'Note','2022-01-01'),(2,'Other','2022-01-01')");
        var country = Model.Find<Country>(db, 1)!;
        var post = country.HasManyThrough<Post, User>(db).RestoreOrCreate(Data(("title", "Draft")));
        Assert.Equal(1L, post.GetKey());
        Assert.False(Model.Find<Post>(db, 1)!.Trashed());
        Assert.True(Model.Query<Post>(db).OnlyTrashed().Find(2)!.Trashed());
        var comment = country.HasOneThrough<Comment, User>(db).CreateOrRestore(Data(("body", "Note")));
        Assert.Equal(1L, comment.GetKey());
        Assert.False(comment.Trashed());
        Assert.True(Model.Query<Comment>(db).OnlyTrashed().Find(2)!.Trashed());
        Execute(db, "UPDATE users SET deleted_at='2022-01-01' WHERE id=1; UPDATE comments SET deleted_at='2022-01-01' WHERE id=1");
        Assert.Throws<SqliteException>(() => country.HasManyThrough<Comment, User>(db).CreateOrRestore(Data(("body", "Note"))));
        var recovered = country.HasManyThrough<Comment, User>(db).WithTrashedParents().CreateOrRestore(Data(("body", "Note")));
        Assert.Equal(1L, recovered.GetKey());
        Assert.False(recovered.Trashed());
        Assert.True(Model.Query<User>(db).OnlyTrashed().Find(1)!.Trashed());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PivotRestoresAttachedAndUnattachedModelsAndCreatesWithAttachmentValues(bool createFirst)
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        Execute(db, "INSERT INTO roles (name,kind,deleted_at) VALUES ('editor','original','2022-01-01'),('unattached','original','2022-01-01'),('other',NULL,'2022-01-01'); " +
            "INSERT INTO role_user VALUES (1,1,'existing')");
        var roles = user.BelongsToMany<Role>(db, "role_user").WithPivot("flag");
        var restored = createFirst
            ? roles.CreateOrRestore(Data(("name", "editor")), Data(("kind", "ignored")), Data(("flag", "ignored")))
            : roles.RestoreOrCreate(Data(("name", "editor")), Data(("kind", "ignored")), Data(("flag", "ignored")));
        Assert.Equal(1L, restored.GetKey());
        Assert.Equal("original", restored["kind"]);
        Assert.False(restored.Trashed());
        Assert.Equal("existing", Assert.IsType<Pivot>(roles.Clone().First()!.GetRelation("pivot"))["flag"]);
        var attached = createFirst
            ? roles.CreateOrRestore(Data(("name", "unattached")), Data(), Data(("flag", "attached")))
            : roles.RestoreOrCreate(Data(("name", "unattached")), Data(), Data(("flag", "attached")));
        Assert.Equal(2L, attached.GetKey());
        Assert.False(attached.Trashed());
        Assert.True(Model.Query<Role>(db).OnlyTrashed().Find(3)!.Trashed());
        var created = createFirst
            ? roles.CreateOrRestore(Data(("name", "admin")), () => Data(("kind", "new")), Data(("flag", "new")))
            : roles.RestoreOrCreate(Data(("name", "admin")), () => Data(("kind", "new")), Data(("flag", "new")));
        Assert.True(created.WasRecentlyCreated);
        Assert.False(created.Trashed());
        Assert.Equal(3, new SqliteQueryBuilder("role_user").Count(db));
        Assert.Equal(4, Model.Query<Role>(db).WithTrashed().Count());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MorphChildAndPivotRestorationUseTypeAndCallerTransaction(bool createFirst)
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        Execute(db, "INSERT INTO comments (body,commentable_id,commentable_type,deleted_at) VALUES ('Morph note',1,'user','2022-01-01'); " +
            "INSERT INTO roles (name,deleted_at) VALUES ('shared','2022-01-01'); " +
            "INSERT INTO roleables VALUES (1,1,'other','other flag')");
        using var transaction = db.BeginTransaction();
        var childRelation = user.MorphOne<Comment>(db, "commentable", transaction: transaction);
        var child = createFirst
            ? childRelation.CreateOrRestore(Data(("body", "Morph note")))
            : childRelation.RestoreOrCreate(Data(("body", "Morph note")));
        Assert.False(child.Trashed());
        Assert.Equal("user", child["commentable_type"]);
        var roles = user.MorphToMany<Role>(db, "roleable", transaction: transaction).WithPivot("flag");
        var role = createFirst
            ? roles.CreateOrRestore(Data(("name", "shared")), Data(), Data(("flag", "user flag")))
            : roles.RestoreOrCreate(Data(("name", "shared")), Data(), Data(("flag", "user flag")));
        Assert.False(role.Trashed());
        Assert.Equal("user flag", Assert.IsType<Pivot>(roles.Clone().First()!.GetRelation("pivot"))["flag"]);
        Assert.Equal(2, new SqliteQueryBuilder("roleables").Count(db, transaction: transaction));
        transaction.Rollback();
        Assert.True(Model.Query<Comment>(db).OnlyTrashed().Find(child.GetKey()!)!.Trashed());
        Assert.True(Model.Query<Role>(db).OnlyTrashed().Find(role.GetKey()!)!.Trashed());
        Assert.Equal(1, new SqliteQueryBuilder("roleables").Count(db));
    }

    [Fact]
    public void NonSoftDeletingModelsAreRejectedBeforeAnyLookupOrCreation()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        Assert.Throws<InvalidOperationException>(() => Model.Query<Plain>(db).RestoreOrCreate());
        Assert.Throws<InvalidOperationException>(() => Model.Query<Plain>(db).CreateOrRestore());
        var user = Model.Find<User>(inner, 1)!;
        var relation = user.BelongsToMany<Plain>(db, "plain_user");
        Assert.Throws<InvalidOperationException>(() => relation.RestoreOrCreate(Data(), Data(), Data()));
        Assert.Throws<InvalidOperationException>(() => relation.CreateOrRestore(Data(), Data(), Data()));
        Assert.Equal(0, db.ReaderCount);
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
            CREATE TABLE countries (id INTEGER PRIMARY KEY);
            INSERT INTO countries VALUES (1),(2);
            CREATE TABLE users (id INTEGER PRIMARY KEY, country_id INTEGER, deleted_at TEXT);
            INSERT INTO users VALUES (1,1,NULL),(2,2,NULL);
            CREATE TABLE records (uuid TEXT PRIMARY KEY NOT NULL, email TEXT UNIQUE NOT NULL, name TEXT,
                removed_on TEXT, created_at TEXT, updated_at TEXT);
            CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, title TEXT, deleted_at TEXT);
            CREATE TABLE comments (id INTEGER PRIMARY KEY, user_id INTEGER, body TEXT UNIQUE,
                commentable_id INTEGER, commentable_type TEXT, deleted_at TEXT);
            CREATE TABLE roles (id INTEGER PRIMARY KEY, name TEXT UNIQUE, kind TEXT, deleted_at TEXT);
            CREATE TABLE role_user (user_id INTEGER, role_id INTEGER, flag TEXT, UNIQUE(user_id,role_id));
            CREATE TABLE roleables (role_id INTEGER, roleable_id INTEGER, roleable_type TEXT, flag TEXT,
                UNIQUE(role_id,roleable_id,roleable_type));
            """);
        return db;
    }
}
