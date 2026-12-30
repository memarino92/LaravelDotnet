using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentBuilderTest::testClone and testCloneModelMakesAFreshCopyOfTheModel.
public sealed class QueryCloningTests
{
    private sealed class User : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        protected override IReadOnlyCollection<string> Fillable => ["title"];
    }
    private sealed class Country : Model { public override bool Timestamps => false; }
    private sealed class Activity : Model { public override bool Timestamps => false; }
    private sealed class Tag : Model { public override bool Timestamps => false; }

    [Fact]
    public void CloneHasIndependentPredicatesAndCallbacksReceiveOnlyTheClone()
    {
        using var db = OpenDatabase();
        var original = Model.Query<User>(db);
        ModelQuery<User>? received = null;
        var calls = 0;
        original.OnClone(query => { calls++; received = query; query.Where("name", "Alice"); });
        var clone = original.Clone();
        Assert.NotSame(original, clone);
        Assert.NotSame(original.QueryBuilder, clone.QueryBuilder);
        Assert.Same(clone, received);
        Assert.Equal(1, calls);
        Assert.Equal("select * from \"users\"", original.QueryBuilder.ToSql());
        Assert.Equal("Alice", Assert.Single(clone.Get())["name"]);
        Assert.Equal(2, original.Get().Count);
        clone.OnClone(query => query.Where("id", -1));
        Assert.Empty(clone.Clone().Get());
        Assert.Single(original.Clone().Get());
        Assert.Throws<ArgumentNullException>(() => original.OnClone(null!));
    }

    [Fact]
    public void RawCloneKeepsBindingsAcrossAllSqlClausesAndCanExtendThemIndependently()
    {
        using var db = OpenDatabase();
        var original = new SqliteQueryBuilder("users as u")
            .SelectRaw("u.id + ? as result", 10)
            .Join("posts as p", join => join.On("p.user_id", "u.id").Where("p.title", "First"))
            .Where("u.name", "Alice").GroupByRaw("u.id + ?", 0)
            .HavingRaw("count(*) > ?", 0).OrderByRaw("u.id + ?", 0).Limit(3).Offset(0).Distinct();
        var sql = original.ToSql();
        var clone = original.Clone();
        Assert.Equal(sql, clone.ToSql());
        Assert.Equal(11L, Assert.Single(clone.Get(db))["result"]);
        clone.SelectRaw("? as extra", 20).Where("u.id", 1).HavingRaw("count(*) < ?", 3);
        Assert.Equal(20L, Assert.Single(clone.Get(db))["extra"]);
        original.Where("u.id", 3);
        Assert.Empty(original.Get(db));
        Assert.Single(clone.Get(db));
    }

    [Fact]
    public void RawClonesSnapshotBlobBindingsAndGroupLimits()
    {
        using var db = OpenDatabase();
        byte[] bytes = [1, 2];
        var original = new SqliteQueryBuilder("posts").SelectRaw("? as payload", bytes).OrderBy("id").GroupLimit(1, "user_id");
        var clone = original.Clone();
        bytes[0] = 9;
        Assert.All(clone.Get(db), row => Assert.Equal(new byte[] { 1, 2 }, Assert.IsType<byte[]>(row["payload"])));
        Assert.All(original.Get(db), row => Assert.Equal(new byte[] { 9, 2 }, Assert.IsType<byte[]>(row["payload"])));
        clone.Offset(1);
        Assert.Single(clone.Get(db));
        Assert.Equal(2, original.Get(db).Count);
    }

    [Fact]
    public void CastsScopesAndAggregateLoadingAliasesAreIndependent()
    {
        using var db = OpenDatabase();
        var original = Model.Query<User>(db).WithCasts(new Dictionary<string, string> { ["flag"] = "boolean" })
            .WithCount<Post>("posts");
        original.Get(); // Materialize the scope before cloning it.
        var clone = original.Clone().WithTrashed().WithCasts(new Dictionary<string, string> { ["flag"] = "integer" });
        clone.WithCount<Post>("filtered", query => query.Where("title", "First"), foreignKey: "user_id");
        Assert.Equal(3, clone.Get().Count);
        Assert.IsType<long>(clone.Find(1)!["flag"]);
        Assert.IsType<bool>(original.Find(1)!["flag"]);
        var users = Model.Query<User>(db).Get();
        original.LoadAggregates(users);
        Assert.Equal(2L, users[0]["posts_count"]);
        Assert.False(users[0].GetAttributes().ContainsKey("filtered_count"));
    }

    [Fact]
    public void EagerLoadRecipesRebindToCloneAndNestedMissingLoadsStayIndependent()
    {
        using var db = OpenDatabase();
        var original = Model.Query<User>(db).WithHasMany<Post>("posts",
            configure: posts => posts.WithBelongsTo<User>("user"));
        var originalEvents = new EventDispatcher();
        original.EventDispatcher = originalEvents;
        var clone = original.Clone();
        var cloneEvents = new EventDispatcher();
        clone.EventDispatcher = cloneEvents;
        var users = clone.Get();
        var posts = Assert.IsType<Post[]>(users[0].GetRelation("posts"));
        Assert.All(posts, post => Assert.Same(cloneEvents, post.EventDispatcher));
        Assert.Same(cloneEvents, Assert.IsType<User>(posts[0].GetRelation("user")).EventDispatcher);
        posts[0].UnsetRelation("user");
        clone.LoadMissing(users);
        Assert.Same(cloneEvents, Assert.IsType<User>(posts[0].GetRelation("user")).EventDispatcher);
        Assert.All(Assert.IsType<Post[]>(original.Get()[0].GetRelation("posts")),
            post => Assert.Same(originalEvents, post.EventDispatcher));
        clone.WithHasMany<Post>("other", "user_id");
        Assert.False(original.Get()[0].RelationLoaded("other"));
    }

    [Fact]
    public void PivotCloneKeepsParentAndDetachesWriteFilters()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var original = user.BelongsToMany<Tag>(db, "tag_user");
        var clone = original.Clone().WherePivot("active", 1);
        Assert.Same(user, clone.Parent);
        Assert.Single(clone.Get());
        Assert.Equal(2, original.Get().Count);
        Assert.Equal(1, clone.Detach());
        Assert.Single(original.Get());
        Assert.Equal(1, original.Detach());
    }

    [Fact]
    public void ChildRelationshipCloneRetainsPersistenceAndTransaction()
    {
        using var db = OpenDatabase();
        using var transaction = db.BeginTransaction();
        var user = Model.Find<User>(db, 1, transaction)!;
        var original = user.HasMany<Post>(db, transaction: transaction);
        var clone = original.Clone();
        Assert.Same(user, clone.Parent);
        clone.Where("title", "First");
        Assert.Single(clone.Get());
        Assert.Equal(2, original.Get().Count);
        var post = clone.FirstOrNew(new Dictionary<string, object?> { ["title"] = "New" });
        Assert.Equal(1L, post["user_id"]);
        Assert.True(post.Save(db, transaction));
        transaction.Rollback();
        Assert.Equal(3, Model.Query<Post>(db).Count());
    }

    [Fact]
    public void RebindsBelongsToPivotThroughAndMorphToEagerLoaders()
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        var users = Model.Query<User>(db).WithBelongsTo<Country>("country")
            .WithBelongsToMany<Tag>("tags", "tag_user");
        var usersClone = users.Clone();
        usersClone.EventDispatcher = events;
        var alice = usersClone.Find(1)!;
        Assert.Same(events, Assert.IsType<Country>(alice.GetRelation("country")).EventDispatcher);
        Assert.All(Assert.IsType<Tag[]>(alice.GetRelation("tags")), tag => Assert.Same(events, tag.EventDispatcher));
        var countries = Model.Query<Country>(db).WithHasManyThrough<Post, User>("posts").Clone();
        countries.EventDispatcher = events;
        Assert.All(Assert.IsType<Post[]>(countries.First()!.GetRelation("posts")), post => Assert.Same(events, post.EventDispatcher));
        var activities = Model.Query<Activity>(db).WithMorphTo("subject", new MorphMap().Register<Post>()).Clone();
        activities.EventDispatcher = events;
        var activity = activities.First()!;
        Assert.Same(events, Assert.IsType<Post>(activity.GetRelation("subject")).EventDispatcher);
        activity.UnsetRelation("subject");
        activities.LoadMissing(activity);
        Assert.Same(events, Assert.IsType<Post>(activity.GetRelation("subject")).EventDispatcher);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, flag INTEGER, deleted_at TEXT); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, title TEXT); " +
            "CREATE TABLE tags (id INTEGER PRIMARY KEY, name TEXT); " +
            "CREATE TABLE tag_user (user_id INTEGER, tag_id INTEGER, active INTEGER); " +
            "INSERT INTO users VALUES (1,'Alice',1,NULL),(2,'Bob',0,'2026-01-01'),(3,'Carol',0,NULL); " +
            "INSERT INTO posts VALUES (1,1,'First'),(2,1,'Second'),(3,3,'Third'); " +
            "INSERT INTO tags VALUES (1,'A'),(2,'B'); INSERT INTO tag_user VALUES (1,1,1),(1,2,0); " +
            "CREATE TABLE countries (id INTEGER PRIMARY KEY); INSERT INTO countries VALUES (1); " +
            "ALTER TABLE users ADD COLUMN country_id INTEGER DEFAULT 1; " +
            "CREATE TABLE activities (id INTEGER PRIMARY KEY, subject_id INTEGER, subject_type TEXT); " +
            "INSERT INTO activities VALUES (1,1,'" + new Post().MorphClass + "')";
        command.ExecuteNonQuery();
        return db;
    }
}
