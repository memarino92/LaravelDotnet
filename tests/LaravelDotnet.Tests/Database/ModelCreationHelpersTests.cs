using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentBuilderCreateOrFirstTest and EloquentBelongsToManyTest creation contracts.
public sealed class ModelCreationHelpersTests
{
    private sealed class Record : Model
    {
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["id", "attr", "val", "count", "required", "parent_id"];
        protected override DateTimeOffset FreshTimestamp() => new(2023, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class GuardedRecord : Model { public override string Table => "records"; }
    private sealed class User : Model
    {
        public override bool Timestamps => false;
        public override string MorphClass => "user";
    }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        protected override IReadOnlyCollection<string> Fillable => ["title"];
    }
    private sealed class Comment : Model
    {
        public override bool Timestamps => false;
        protected override IReadOnlyCollection<string> Fillable => ["body"];
    }
    private sealed class Tag : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["name", "kind"];
    }

    [Theory]
    [InlineData("first")]
    [InlineData("create")]
    [InlineData("update")]
    public void CreatesNewRecordWithFactoryAndPreservesBuilder(string operation)
    {
        using var db = OpenDatabase();
        var query = Model.Query<Record>(db).Where("count", ">=", 0);
        var originalSql = query.QueryBuilder.ToSql();
        var calls = 0;
        IReadOnlyDictionary<string, object?> Values() { calls++; return Data(("val", "bar")); }
        var model = operation switch
        {
            "first" => query.FirstOrCreate(Data(("attr", "foo")), Values),
            "create" => query.CreateOrFirst(Data(("attr", "foo")), Values),
            _ => query.UpdateOrCreate(Data(("attr", "foo")), Values)
        };
        Assert.True(model.Exists);
        Assert.True(model.WasRecentlyCreated);
        Assert.False(model.IsDirty());
        Assert.Equal(1, calls);
        Assert.Equal("foo", model["attr"]);
        Assert.Equal("bar", model["val"]);
        Assert.Equal("2023-01-01 00:00:00", model.GetAttributes()["created_at"]);
        Assert.Equal(originalSql, query.QueryBuilder.ToSql());
        Assert.Equal("bar", Model.Find<Record>(db, model.GetKey()!)!["val"]);
        Assert.Equal(1, Model.Query<Record>(db).Count());
    }

    [Fact]
    public void ExistingFirstOrCreateDoesNotEvaluateValuesOrWrite()
    {
        using var inner = OpenDatabase();
        var existing = Model.Query<Record>(inner).Create(Data(("attr", "foo"), ("val", "bar")));
        using var db = new CountingDbConnection(inner);
        var query = Model.Query<Record>(db);
        var found = query.FirstOrCreate(Data(("attr", "foo")), () => throw new InvalidOperationException("Unused factory"));
        Assert.Equal(existing.GetKey(), found.GetKey());
        Assert.False(found.WasRecentlyCreated);
        Assert.Equal("bar", found["val"]);
        Assert.Equal(1, db.ReaderCount);
        Assert.DoesNotContain("where", query.QueryBuilder.ToSql());
    }

    [Fact]
    public void CreateOrFirstRetrievesUniqueConflictAndKeepsExistingValues()
    {
        using var db = OpenDatabase();
        var existing = Model.Query<Record>(db).Create(Data(("attr", "foo"), ("val", "bar")));
        var found = Model.Query<Record>(db).CreateOrFirst(Data(("attr", "foo")), Data(("val", "baz")));
        Assert.Equal(existing.GetKey(), found.GetKey());
        Assert.False(found.WasRecentlyCreated);
        Assert.Equal("bar", found["val"]);
        Assert.Equal(1, Model.Query<Record>(db).Count());
        var byPrimaryKey = Model.Query<Record>(db).CreateOrFirst(Data(("id", existing.GetKey())), Data(("attr", "other")));
        Assert.Equal(existing.GetKey(), byPrimaryKey.GetKey());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecoversDeterministicInsertRaceAndCanUpdateTheWinner(bool update)
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        events.Listen("eloquent.creating: " + typeof(Record).FullName, _ =>
            Model.Query<Record>(db).Create(Data(("attr", "race"), ("val", "winner"))));
        var query = Model.Query<Record>(db);
        query.EventDispatcher = events;
        var result = update
            ? query.UpdateOrCreate(Data(("attr", "race")), Data(("val", "updated")))
            : query.FirstOrCreate(Data(("attr", "race")), Data(("val", "ignored")));
        Assert.False(result.WasRecentlyCreated);
        Assert.Equal(update ? "updated" : "winner", result["val"]);
        Assert.Equal(result["val"], Model.Find<Record>(db, result.GetKey()!)!["val"]);
        Assert.Equal(1, Model.Query<Record>(db).Count());
    }

    [Fact]
    public void UpdatePreservesUnspecifiedColumnsAndCreatedTimestampAndCallsFactoryOnce()
    {
        using var db = OpenDatabase();
        Execute(db, "INSERT INTO records (attr,val,count,created_at,updated_at) VALUES ('foo','bar',5,'2022-12-31 00:00:00','2022-12-31 00:00:00')");
        var calls = 0;
        var record = Model.Query<Record>(db).UpdateOrCreate(Data(("attr", "foo")), () =>
        {
            calls++;
            return Data(("val", "baz"));
        });
        Assert.Equal(1, calls);
        Assert.False(record.WasRecentlyCreated);
        Assert.Equal("baz", record["val"]);
        Assert.Equal(5L, record["count"]);
        var stored = Model.Find<Record>(db, record.GetKey()!)!.GetAttributes();
        Assert.Equal("2022-12-31 00:00:00", stored["created_at"]);
        Assert.Equal("2023-01-01 00:00:00", stored["updated_at"]);
    }

    [Fact]
    public void CreationMergesValuesOverAttributesAndHonorsCastsAndGuarding()
    {
        using var db = OpenDatabase();
        var record = Model.Query<Record>(db).WithCasts(new Dictionary<string, string> { ["count"] = "integer" })
            .FirstOrCreate(Data(("attr", "lookup"), ("val", "old")), Data(("attr", "actual"), ("val", "new"), ("count", "7")));
        Assert.Equal("actual", record["attr"]);
        Assert.Equal("new", record["val"]);
        Assert.Equal(7L, record["count"]);
        var guarded = Model.Query<Record>(db).CreateOrFirst(Data(("attr", "guarded")), Data(("deleted_at", "date")));
        Assert.False(guarded.GetAttributes().ContainsKey("deleted_at"));
        Assert.Throws<MassAssignmentException>(() => Model.Query<GuardedRecord>(db).CreateOrFirst(Data(("attr", "blocked"))));
        Assert.Equal(2, Model.Query<Record>(db).Count());
    }

    [Theory]
    [InlineData("required", null, 1299)]
    [InlineData("val", "bad", 275)]
    [InlineData("parent_id", 999, 787)]
    public void NonUniqueConstraintFailuresPropagateWithoutRecoveryRead(string column, object? value, int expectedCode)
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var error = Assert.Throws<SqliteException>(() => Model.Query<Record>(db).CreateOrFirst(Data(("attr", "foo")), Data((column, value))));
        Assert.Equal(expectedCode, error.SqliteExtendedErrorCode);
        Assert.Equal(0, db.ReaderCount);
        Assert.Equal(0, Model.Query<Record>(inner).Count());
    }

    [Fact]
    public void HiddenOrUnmatchedUniqueConflictIsRethrown()
    {
        using var db = OpenDatabase();
        Execute(db, "INSERT INTO records (attr,deleted_at) VALUES ('foo','2023-01-01')");
        Assert.Equal(2067, Assert.Throws<SqliteException>(() => Model.Query<Record>(db).FirstOrCreate(Data(("attr", "foo")))).SqliteExtendedErrorCode);
        Assert.Equal(2067, Assert.Throws<SqliteException>(() => Model.Query<Record>(db).CreateOrFirst(Data(("attr", "different")), Data(("attr", "foo")))).SqliteExtendedErrorCode);
        Assert.False(Model.Query<Record>(db).WithTrashed().CreateOrFirst(Data(("attr", "foo"))).WasRecentlyCreated);
    }

    [Fact]
    public void SavepointRollsBackFailedAttemptSideEffectsAndKeepsOuterTransactionUsable()
    {
        using var db = OpenDatabase();
        Model.Query<Record>(db).Create(Data(("attr", "foo")));
        using var transaction = db.BeginTransaction();
        Execute(db, "INSERT INTO audit VALUES ('before')", transaction);
        var events = new EventDispatcher();
        events.Listen("eloquent.creating: " + typeof(Record).FullName, _ => Execute(db, "INSERT INTO audit VALUES ('failed attempt')", transaction));
        var query = Model.Query<Record>(db, transaction);
        query.EventDispatcher = events;
        Assert.False(query.CreateOrFirst(Data(("attr", "foo"))).WasRecentlyCreated);
        Assert.Equal(1, new SqliteQueryBuilder("audit").Count(db, transaction: transaction));
        Model.Query<Record>(db, transaction).FirstOrCreate(Data(("attr", "second")));
        Assert.Equal(2, Model.Query<Record>(db, transaction).Count());
        transaction.Rollback();
        Assert.Equal(1, Model.Query<Record>(db).Count());
        Assert.Equal(0, new SqliteQueryBuilder("audit").Count(db));
    }

    [Fact]
    public void ChildAndMorphRelationsAssignParentKeysAndKeepLookupsScoped()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var other = Model.Find<User>(db, 2)!;
        var post = user.HasMany<Post>(db).FirstOrCreate(Data(("title", "Draft")));
        Assert.True(post.WasRecentlyCreated);
        Assert.Equal(1L, post["user_id"]);
        Assert.False(user.HasMany<Post>(db).CreateOrFirst(Data(("title", "Draft"))).WasRecentlyCreated);
        var otherPost = other.HasOne<Post>(db).UpdateOrCreate(Data(("title", "Draft")));
        Assert.NotEqual(post.GetKey(), otherPost.GetKey());
        Assert.Equal(2L, otherPost["user_id"]);
        var comment = user.MorphMany<Comment>(db, "commentable").CreateOrFirst(Data(("body", "Note")));
        Assert.Equal(1L, comment["commentable_id"]);
        Assert.Equal("user", comment["commentable_type"]);
        Assert.False(user.MorphOne<Comment>(db, "commentable").FirstOrCreate(Data(("body", "Note"))).WasRecentlyCreated);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PivotHelpersAttachExistingAndNewRecordsAndRecoverDuplicateAttachment(bool createFirst)
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var existing = Model.Query<Tag>(db).Create(Data(("name", "Existing"), ("kind", "old")));
        var relation = user.BelongsToMany<Tag>(db, "tag_user").WithPivot("flag");
        var found = createFirst
            ? relation.CreateOrFirst(Data(("name", "Existing")), Data(("kind", "ignored")), Data(("flag", "joined")))
            : relation.FirstOrCreate(Data(("name", "Existing")), () => throw new InvalidOperationException("unused"), Data(("flag", "joined")));
        Assert.Equal(existing.GetKey(), found.GetKey());
        Assert.False(found.WasRecentlyCreated);
        Assert.Equal("old", found["kind"]);
        Assert.Equal("joined", Assert.IsType<Pivot>(relation.Clone().First()!.GetRelation("pivot"))["flag"]);
        Assert.Equal(existing.GetKey(), relation.CreateOrFirst(Data(("name", "Existing"))).GetKey());
        var created = relation.FirstOrCreate(Data(("name", "New")), Data(("kind", "new")), Data(("flag", "new flag")));
        Assert.True(created.WasRecentlyCreated);
        var calls = 0;
        var updated = relation.UpdateOrCreate(Data(("name", "Existing")), () => { calls++; return Data(("kind", "updated")); });
        Assert.Equal(1, calls);
        Assert.Equal("updated", updated["kind"]);
        Assert.Equal(2, Model.Query<Tag>(db).Count());
        Assert.Equal(2, relation.Get().Count);
    }

    [Fact]
    public void PivotConflictRecoveryUsesSavepointsAndHonorsRemovedSoftDeleteScope()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        Execute(db, "INSERT INTO tags (name,deleted_at) VALUES ('Hidden','2023-01-01')");
        using var transaction = db.BeginTransaction();
        var relation = user.BelongsToMany<Tag>(db, "tag_user", transaction: transaction).WithPivot("flag");
        Assert.Throws<SqliteException>(() => relation.CreateOrFirst(Data(("name", "Hidden"))));
        relation.WithTrashed();
        Assert.False(relation.CreateOrFirst(Data(("name", "Hidden"))).WasRecentlyCreated);
        Assert.False(relation.CreateOrFirst(Data(("name", "Hidden"))).WasRecentlyCreated);
        var created = relation.UpdateOrCreate(Data(("name", "New")), Data(("kind", "new")), Data(("flag", "flag")));
        Assert.True(created.WasRecentlyCreated);
        Assert.Equal(2, relation.Get().Count);
        transaction.Rollback();
        Assert.Equal(1, Model.Query<Tag>(db).WithTrashed().Count());
        Assert.Equal(0, new SqliteQueryBuilder("tag_user").Count(db));
    }

    [Fact]
    public void MorphPivotHelpersAttachWithTypeAndAvoidUnrelatedMorphRows()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var tag = Model.Query<Tag>(db).Create(Data(("name", "Shared")));
        Execute(db, "INSERT INTO taggables VALUES (1,1,'other','other flag')");
        var relation = user.MorphToMany<Tag>(db, "taggable").WithPivot("flag");
        Assert.Equal(tag.GetKey(), relation.FirstOrCreate(Data(("name", "Shared")), Data(), Data(("flag", "user flag"))).GetKey());
        Assert.Equal("user flag", Assert.IsType<Pivot>(relation.Clone().First()!.GetRelation("pivot"))["flag"]);
        Assert.Equal(tag.GetKey(), relation.CreateOrFirst(Data(("name", "Shared"))).GetKey());
        Assert.Equal(2, new SqliteQueryBuilder("taggables").Count(db));
        Assert.Equal(1, Model.Query<Tag>(db).Count());
    }

    [Fact]
    public void FirstOrCreateRecoversAttachmentRaceWithoutEvaluatingCreationValues()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        Model.Query<Tag>(db).Create(Data(("name", "Shared")));
        var events = new EventDispatcher();
        events.Listen("eloquent.retrieved: " + typeof(Tag).FullName,
            _ => Execute(db, "INSERT INTO tag_user (user_id,tag_id,flag) VALUES (1,1,'winner')"));
        var relation = user.BelongsToMany<Tag>(db, "tag_user");
        relation.EventDispatcher = events;
        var found = relation.FirstOrCreate(Data(("name", "Shared")), () => throw new InvalidOperationException("unused"));
        Assert.Equal(1L, found.GetKey());
        Assert.False(found.WasRecentlyCreated);
        Assert.Equal("winner", Assert.Single(new SqliteQueryBuilder("tag_user").Get(db))["flag"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PivotUnrelatedLookupRetainsRemovedGlobalScopeButDropsExplicitFilters(bool onlyTrashed)
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        Execute(db, onlyTrashed
            ? "INSERT INTO tags (name) VALUES ('Existing')"
            : "INSERT INTO tags (name,deleted_at) VALUES ('Existing','2023-01-01')");
        var relation = user.BelongsToMany<Tag>(db, "tag_user");
        if (onlyTrashed) relation.OnlyTrashed();
        else relation.WithoutTrashed();
        var found = relation.FirstOrCreate(Data(("name", "Existing")));
        Assert.False(found.WasRecentlyCreated);
        Assert.Equal(1L, found.GetKey());
        Assert.Equal(1, new SqliteQueryBuilder("tag_user").Count(db));
    }

    [Fact]
    public void SavepointRollsBackRelatedInsertWhenAttachmentFailsAndFilteredConflictsRethrow()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        using var transaction = db.BeginTransaction();
        var relation = user.BelongsToMany<Tag>(db, "tag_user", transaction: transaction);
        var failure = Assert.Throws<SqliteException>(() => relation.CreateOrFirst(Data(("name", "Failed")), Data(), Data(("flag", "bad"))));
        Assert.Equal(275, failure.SqliteExtendedErrorCode);
        Assert.Equal(0, Model.Query<Tag>(db, transaction).Count());
        relation.FirstOrCreate(Data(("name", "Good")), Data(), Data(("flag", "actual")));
        relation.WherePivot("flag", "expected");
        Assert.Equal(2067, Assert.Throws<SqliteException>(() => relation.CreateOrFirst(Data(("name", "Good")))).SqliteExtendedErrorCode);
        Assert.Equal(1, Model.Query<Tag>(db, transaction).Count());
        transaction.Commit();
        Assert.Equal(1, Model.Query<Tag>(db).Count());
    }

    private static Dictionary<string, object?> Data(params (string Key, object? Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value);

    private static void Execute(SqliteConnection db, string sql, SqliteTransaction? transaction = null)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        db.Open();
        Execute(db, """
            CREATE TABLE users (id INTEGER PRIMARY KEY);
            INSERT INTO users VALUES (1),(2);
            CREATE TABLE records (id INTEGER PRIMARY KEY, attr TEXT NOT NULL UNIQUE,
                val TEXT CHECK(val != 'bad'), count INTEGER NOT NULL DEFAULT 0,
                required TEXT NOT NULL DEFAULT 'ok', parent_id INTEGER REFERENCES users(id),
                created_at TEXT, updated_at TEXT, deleted_at TEXT);
            CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, title TEXT, UNIQUE(user_id,title));
            CREATE TABLE comments (id INTEGER PRIMARY KEY, commentable_id INTEGER, commentable_type TEXT,
                body TEXT, UNIQUE(commentable_type,commentable_id,body));
            CREATE TABLE tags (id INTEGER PRIMARY KEY, name TEXT UNIQUE, kind TEXT, deleted_at TEXT);
            CREATE TABLE tag_user (user_id INTEGER REFERENCES users(id), tag_id INTEGER REFERENCES tags(id),
                flag TEXT CHECK(flag != 'bad'), UNIQUE(user_id,tag_id));
            CREATE TABLE taggables (tag_id INTEGER, taggable_id INTEGER, taggable_type TEXT, flag TEXT,
                UNIQUE(tag_id,taggable_id,taggable_type));
            CREATE TABLE audit (message TEXT);
            """);
        return db;
    }
}
