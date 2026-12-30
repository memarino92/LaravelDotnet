using System.Data.Common;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentIntegrationTest touching/no-touching and bidirectional chaperone cases.
public sealed class ModelRelationshipTouchTests
{
    private const string Before = "2020-01-01 00:00:00";
    private const string After = "2026-03-26 00:00:00";
    private class Timed : Model
    {
        protected override IReadOnlyCollection<string> Guarded => [];
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private class User : Timed
    {
        public override string Table => "users";
        public override bool UsesSoftDeletes => true;
    }
    private sealed class UntimedUser : User { public override bool Timestamps => false; }
    private sealed class NoUpdatedUser : User { public override string? UpdatedAtColumn => null; }
    private class Post : Timed
    {
        public override string Table => "posts";
        protected override IReadOnlyCollection<string> TouchedRelations => ["user"];
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "user" => BelongsTo<User>(connection, "user_id", transaction: transaction, relationName: name),
            _ => base.BuildRelationship(name, connection, transaction)
        };
    }
    private sealed class Comment : Timed
    {
        public override string Table => "comments";
        protected override IReadOnlyCollection<string> TouchedRelations => ["post"];
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "post" => BelongsTo<Post>(connection, "post_id", transaction: transaction, relationName: name),
            _ => base.BuildRelationship(name, connection, transaction)
        };
    }
    private sealed class Category : Timed
    {
        public override string Table => "categories";
        protected override IReadOnlyCollection<string> TouchedRelations => ["parent", "children"];
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "parent" => BelongsTo<Category>(connection, "parent_id", transaction: transaction, relationName: name),
            "children" => HasMany<Category>(connection, "parent_id", transaction: transaction).Inverse("parent"),
            _ => base.BuildRelationship(name, connection, transaction)
        };
    }
    private sealed class PolymorphicComment : Timed
    {
        private static readonly MorphMap Types = new MorphMap().Register<Post>("post").Register<User>("user");
        public override string Table => "comments";
        protected override IReadOnlyCollection<string> TouchedRelations => ["owner"];
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "owner" => MorphTo(connection, name, Types, transaction: transaction),
            _ => base.BuildRelationship(name, connection, transaction)
        };
    }

    [Theory]
    [InlineData("save")]
    [InlineData("touch")]
    [InlineData("delete")]
    public void ChildWritesTouchParent(string operation)
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        switch (operation)
        {
            case "save": post["name"] = "Changed"; Assert.True(post.Save(db)); break;
            case "touch": Assert.True(post.Touch(db)); break;
            case "delete": Assert.True(post.Delete(db)); break;
        }
        Assert.Equal(After, Model.Find<User>(db, 1)!["updated_at"]);
        if (operation != "delete") Assert.Equal(After, Model.Find<Post>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void CreationTouchesMultipleLevelsAndMissingOwnerStopsTheChain()
    {
        using var db = OpenDatabase();
        var missing = Model.Query<Comment>(db).Create(new Dictionary<string, object?> { ["post_id"] = 99, ["content"] = "Missing" });
        Assert.True(missing.Exists);
        Assert.Null(missing.GetRelation("post"));
        Assert.Equal(Before, Model.Find<Post>(db, 1)!["updated_at"]);
        Assert.Equal(Before, Model.Find<User>(db, 1)!["updated_at"]);
        Model.Query<Comment>(db).Create(new Dictionary<string, object?> { ["post_id"] = 1, ["content"] = "Comment" });
        Assert.Equal(After, Model.Find<Post>(db, 1)!["updated_at"]);
        Assert.Equal(After, Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SuppressionSkipsOnlyTheSelectedAncestor(bool suppressPost)
    {
        using var db = OpenDatabase();
        using (Model.WithoutTouchingOn(suppressPost ? typeof(Post) : typeof(User)))
            Model.Query<Comment>(db).Create(new Dictionary<string, object?> { ["post_id"] = 1 });
        Assert.Equal(suppressPost ? Before : After, Model.Find<Post>(db, 1)!["updated_at"]);
        Assert.Equal(suppressPost ? After : Before, Model.Find<User>(db, 1)!["updated_at"]);
        Assert.False(Model.IsIgnoringTouch<Post>());
        Assert.False(Model.IsIgnoringTouch<User>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoTouchScopeDoesNotSuppressOwnTimestamps(bool delete)
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        using (Model.WithoutTouching<Model>())
        {
            if (delete) Assert.True(post.Delete(db));
            else { post["name"] = "Changed"; Assert.True(post.Save(db)); }
        }
        Assert.Equal(Before, Model.Find<User>(db, 1)!["updated_at"]);
        if (!delete) Assert.Equal(After, Model.Find<Post>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void NestedScopesSupportInheritanceAndUnwindAfterExceptions()
    {
        Assert.Throws<InvalidOperationException>((Action)(() =>
        {
            using var outer = Model.WithoutTouching<User>();
            Assert.True(Model.IsIgnoringTouch<User>());
            using (Model.WithoutTouching<User>()) Assert.True(Model.IsIgnoringTouch<User>());
            Assert.True(Model.IsIgnoringTouch<User>());
            using var inner = Model.WithoutTouching<Model>();
            Assert.True(Model.IsIgnoringTouch<Post>());
            throw new InvalidOperationException("unwind");
        }));
        Assert.False(Model.IsIgnoringTouch<User>());
        Assert.False(Model.IsIgnoringTouch<Post>());
        Assert.True(Model.IsIgnoringTouch<UntimedUser>());
        Assert.True(Model.IsIgnoringTouch<NoUpdatedUser>());
    }

    [Fact]
    public void CachedParentIsNotSavedOrOverwrittenAndOnlySavedEventFires()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var user = Model.Find<User>(db, 1)!;
        user["name"] = "Uncommitted";
        post.SetRelation("user", user);
        var events = new EventDispatcher();
        post.EventDispatcher = events;
        var observed = new List<string>();
        foreach (var name in new[] { "saving", "updating", "updated", "saved" })
            events.Listen("eloquent." + name + ": " + typeof(User).FullName, _ => { observed.Add(name); });
        post["name"] = "Changed";
        Assert.True(post.Save(db));
        Assert.Equal(new[] { "saved" }, observed);
        Assert.Same(user, post.GetRelated("user", db));
        Assert.True(user.IsDirty("name"));
        Assert.Equal(Before, user["updated_at"]);
        var fresh = Model.Find<User>(db, 1)!;
        Assert.Equal("Original", fresh["name"]);
        Assert.Equal(After, fresh["updated_at"]);
    }

    [Fact]
    public void CleanSavesAndCancelledWritesDoNotTouchOwners()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        Assert.True(post.Save(db));
        Assert.False(post.RelationLoaded("user"));
        var events = new EventDispatcher();
        events.Listen("eloquent.updating: " + typeof(Post).FullName, _ => false);
        events.Listen("eloquent.deleting: " + typeof(Post).FullName, _ => false);
        post.EventDispatcher = events;
        post["name"] = "Cancelled";
        Assert.False(post.Save(db));
        Assert.False(post.Delete(db));
        Assert.Equal(Before, Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void QuietWritesSuppressParentEventsButStillTouchRows()
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        var saved = 0;
        events.Listen("eloquent.saved: " + typeof(User).FullName, _ => { saved++; });
        events.Listen("eloquent.retrieved: " + typeof(User).FullName, _ => { saved++; });
        var post = Model.Find<Post>(db, 1)!;
        post.EventDispatcher = events;
        post["name"] = "Quiet";
        Assert.True(post.SaveQuietly(db));
        Assert.Equal(0, saved);
        Assert.Equal(After, Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void PolymorphicParentTouchContinuesThroughItsTypedRelationships()
    {
        using var db = OpenDatabase();
        var comment = Model.Query<PolymorphicComment>(db).Create(new Dictionary<string, object?>
        {
            ["owner_type"] = "post", ["owner_id"] = 1
        });
        Assert.IsType<Post>(comment.GetRelation("owner"));
        Assert.Equal(After, Model.Find<Post>(db, 1)!["updated_at"]);
        Assert.Equal(After, Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void OrdinaryRelationTouchBypassesAutomaticSoftDeleteScopeButRetainsExplicitConstraints()
    {
        using var db = OpenDatabase();
        using var command = db.CreateCommand();
        command.CommandText = "UPDATE users SET deleted_at = '2021-01-01 00:00:00' WHERE id = 1";
        command.ExecuteNonQuery();
        var post = Model.Find<Post>(db, 1)!;
        var relation = post.BelongsTo<User>(db, "user_id");
        Assert.Null(relation.GetResults()); // Applying scopes during a read must not contaminate the touch.
        Assert.Equal(1, relation.Touch());
        Assert.Equal(After, Model.Query<User>(db).WithTrashed().Find(1)!["updated_at"]);
        relation.Where("name", "Missing");
        Assert.Equal(0, relation.Touch());
    }

    [Fact]
    public void ManyToManyTouchUsesPivotMembershipAndKeepsRelatedSoftDeleteScope()
    {
        using var db = OpenDatabase();
        using var command = db.CreateCommand();
        command.CommandText = """
            INSERT INTO users VALUES (2,'Second',NULL,'2020-01-01 00:00:00','2021-01-01 00:00:00');
            INSERT INTO users VALUES (3,'Other',NULL,'2020-01-01 00:00:00',NULL);
            CREATE TABLE post_user (post_id INTEGER, user_id INTEGER, active INTEGER);
            INSERT INTO post_user VALUES (1,1,1),(1,2,1),(1,3,0);
            """;
        command.ExecuteNonQuery();
        var post = Model.Find<Post>(db, 1)!;
        var relation = post.BelongsToMany<User>(db, "post_user", "post_id", "user_id").WherePivot("active", 1);
        relation.Where("users.name", "Missing"); // Laravel uses pivot membership, rather than this read filter.
        Assert.Equal(1, relation.Touch());
        Assert.Equal(After, Model.Find<User>(db, 1)!["updated_at"]);
        Assert.Equal(Before, Model.Query<User>(db).WithTrashed().Find(2)!["updated_at"]);
        Assert.Equal(Before, Model.Find<User>(db, 3)!["updated_at"]);
        using (Model.WithoutTouching<User>()) Assert.Null(relation.Touch());
    }

    [Fact]
    public void SingularAndPluralChildRelationsReturnTheirNaturalResultsThroughTheInterface()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        IModelRelation one = user.HasOne<Post>(db, "user_id");
        IModelRelation many = user.HasMany<Post>(db, "user_id");
        Assert.IsType<Post>(one.GetResults());
        Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<Post>>(many.GetResults()));
        Assert.Equal(1, many.Touch());
        Assert.Equal(After, Model.Find<Post>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void ParentEventFailureRollsBackSaveOrFailAndReleasesRecursionGuard()
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        events.Listen("eloquent.saved: " + typeof(User).FullName, (Func<EventContext, object?>)(_ => throw new InvalidOperationException("parent")));
        var post = Model.Find<Post>(db, 1)!;
        post.EventDispatcher = events;
        post["name"] = "Changed";
        Assert.Throws<InvalidOperationException>(() => post.SaveOrFail(db));
        Assert.Equal(Before, Model.Find<User>(db, 1)!["updated_at"]);
        Assert.Equal("Post", Model.Find<Post>(db, 1)!["name"]);
        post.EventDispatcher = null;
        ((Model)post.GetRelation("user")!).EventDispatcher = null;
        Assert.True(post.SaveOrFail(db));
        Assert.Equal(After, Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void TouchingUsesSuppliedTransactionAndRollsBackWithChild()
    {
        using var db = OpenDatabase();
        using (var transaction = db.BeginTransaction())
        {
            var post = Model.Find<Post>(db, 1, transaction)!;
            post["name"] = "Transactional";
            Assert.True(post.Save(db, transaction));
            Assert.Equal(After, Model.Find<User>(db, 1, transaction)!["updated_at"]);
            transaction.Rollback();
        }
        Assert.Equal(Before, Model.Find<User>(db, 1)!["updated_at"]);
        Assert.Equal("Post", Model.Find<Post>(db, 1)!["name"]);
    }

    [Fact]
    public void ChaperonedBidirectionalTouchingTerminatesAndTouchesBothRows()
    {
        using var db = OpenDatabase();
        var parent = Model.Find<Category>(db, 1)!;
        var child = Assert.Single((IReadOnlyList<Category>)parent.GetRelated("children", db)!);
        Assert.Same(parent, child.GetRelation("parent"));
        child["name"] = "Changed";
        Assert.True(child.Save(db));
        Assert.Equal(After, Model.Find<Category>(db, 1)!["updated_at"]);
        Assert.Equal(After, Model.Find<Category>(db, 2)!["updated_at"]);
    }

    [Fact]
    public void ReloadedCyclicParentsTerminateWithoutInverseCaches()
    {
        using var db = OpenDatabase();
        using var command = db.CreateCommand();
        command.CommandText = "UPDATE categories SET parent_id = 2 WHERE id = 1";
        command.ExecuteNonQuery();
        var category = Model.Find<Category>(db, 2)!;
        category.TouchOwners(db);
        Assert.Equal(After, Model.Find<Category>(db, 1)!["updated_at"]);
        Assert.Equal(After, Model.Find<Category>(db, 2)!["updated_at"]);
    }

    [Fact]
    public void RuntimeTouchNamesAreDetachedAndCanDisableTouching()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        Assert.True(post.Touches("user"));
        var names = new[] { "user" };
        post.SetTouchedRelations(names);
        names[0] = "invalid";
        Assert.Equal(new[] { "user" }, post.GetTouchedRelations());
        post.SetTouchedRelations([]);
        post["name"] = "Changed";
        Assert.True(post.Save(db));
        Assert.Equal(Before, Model.Find<User>(db, 1)!["updated_at"]);
        Assert.Throws<InvalidOperationException>(() => post.Relationship("missing", db));
    }

    [Theory]
    [InlineData("save")]
    [InlineData("save-quietly")]
    [InlineData("save-or-fail")]
    [InlineData("update")]
    [InlineData("update-quietly")]
    [InlineData("update-or-fail")]
    [InlineData("save-or-ignore")]
    [InlineData("save-or-ignore-target")]
    public void PerSaveTouchOptionSkipsOwnersAndDoesNotPersistIntoFutureOperations(string operation)
    {
        using var db = OpenDatabase();
        var post = operation.StartsWith("save-or-ignore", StringComparison.Ordinal) ? new Post() : Model.Find<Post>(db, 1)!;
        if (!post.Exists) post["user_id"] = 1;
        post["name"] = "Changed";
        var values = new Dictionary<string, object?> { ["name"] = "Changed" };
        var saved = operation switch
        {
            "save" => post.Save(db, touch: false),
            "save-quietly" => post.SaveQuietly(db, touch: false),
            "save-or-fail" => post.SaveOrFail(db, touch: false),
            "update" => post.Update(db, values, touch: false),
            "update-quietly" => post.UpdateQuietly(db, values, touch: false),
            "update-or-fail" => post.UpdateOrFail(db, values, touch: false),
            "save-or-ignore" => post.SaveOrIgnore(db, touch: false),
            "save-or-ignore-target" => post.SaveOrIgnore(db, "id", touch: false),
            _ => throw new InvalidOperationException()
        };
        Assert.True(saved);
        Assert.False(post.IsDirty());
        Assert.False(post.RelationLoaded("user"));
        Assert.Equal("Changed", Model.Find<Post>(db, post.GetKey()!)!["name"]);
        Assert.Equal(After, Model.Find<Post>(db, post.GetKey()!)!["updated_at"]);
        Assert.Equal(Before, Model.Find<User>(db, 1)!["updated_at"]);
        post["name"] = "Next operation";
        Assert.True(post.Save(db));
        Assert.Equal(After, Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Fact]
    public void TouchFalseRetainsOwnEventsAndIsForwardedInsideCallerTransactions()
    {
        using var db = OpenDatabase();
        var post = Model.Find<Post>(db, 1)!;
        var events = new EventDispatcher();
        var observed = new List<string>();
        post.EventDispatcher = events;
        foreach (var name in new[] { "saving", "updating", "updated", "saved" })
            events.Listen("eloquent." + name + ": " + typeof(Post).FullName, _ => { observed.Add(name); });
        using (var transaction = db.BeginTransaction())
        {
            Assert.True(post.UpdateOrFail(db, new Dictionary<string, object?> { ["name"] = "Transactional" }, transaction, touch: false));
            Assert.Equal(new[] { "saving", "updating", "updated", "saved" }, observed);
            Assert.Equal(Before, Model.Find<User>(db, 1, transaction)!["updated_at"]);
            Assert.Equal("Transactional", Model.Find<Post>(db, 1, transaction)!["name"]);
            transaction.Rollback();
        }
        Assert.Equal("Post", Model.Find<Post>(db, 1)!["name"]);
        Assert.Equal(Before, Model.Find<User>(db, 1)!["updated_at"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, created_at TEXT, updated_at TEXT, deleted_at TEXT);
            CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, name TEXT, created_at TEXT, updated_at TEXT);
            CREATE TABLE comments (id INTEGER PRIMARY KEY, post_id INTEGER, content TEXT, owner_type TEXT, owner_id INTEGER, created_at TEXT, updated_at TEXT);
            CREATE TABLE categories (id INTEGER PRIMARY KEY, parent_id INTEGER, name TEXT, created_at TEXT, updated_at TEXT);
            INSERT INTO users VALUES (1,'Original','2020-01-01 00:00:00','2020-01-01 00:00:00',NULL);
            INSERT INTO posts VALUES (1,1,'Post','2020-01-01 00:00:00','2020-01-01 00:00:00');
            INSERT INTO categories VALUES (1,NULL,'Parent','2020-01-01 00:00:00','2020-01-01 00:00:00'),
                (2,1,'Child','2020-01-01 00:00:00','2020-01-01 00:00:00');
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
