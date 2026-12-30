using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentBuilderTest FindMany/FindOrFail/FindSole contracts, Builder::firstOrNew,
// and HasOneOrMany::firstOrNew guarded relationship assignment.
public sealed class ModelQueryRetrievalTests
{
    private sealed class User : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["name", "flag"];
    }
    private sealed class SlugUser : Model
    {
        public override bool Timestamps => false;
        public override string KeyName => "uuid";
        public override bool Incrementing => false;
    }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        public override string MorphClass => "post";
        protected override IReadOnlyCollection<string> Fillable => ["title"];
    }
    private sealed class Comment : Model
    {
        public override bool Timestamps => false;
        protected override IReadOnlyCollection<string> Fillable => ["body"];
    }

    [Fact]
    public void FindsManyDistinctRowsWithOrderingScopesAndEagerLoading()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var users = Model.Query<User>(db).OrderBy("id", "desc").WithHasMany<Post>("posts").FindMany(new[] { 1, 1, 2, 3, 99 });
        Assert.Equal(new object?[] { 3L, 1L }, users.Select(user => user.GetKey()));
        Assert.Equal(2, db.ReaderCount);
        Assert.Single(Assert.IsType<Post[]>(users[0].GetRelation("posts")));
        Assert.Equal(2, Assert.IsType<Post[]>(users[1].GetRelation("posts")).Length);
        Assert.Equal(3, Model.Query<User>(inner).WithTrashed().FindMany(new[] { 1, 2, 3 }).Count);
    }

    [Fact]
    public void ReportsOnlyMissingIdsIncludingScopedOutRows()
    {
        using var db = OpenDatabase();
        var error = Assert.Throws<ModelNotFoundException>(() => Model.Query<User>(db).FindOrFailMany(new[] { 1, 2, 99, 99 }));
        Assert.Equal(typeof(User), error.ModelType);
        Assert.Equal(new object?[] { 2, 99, 99 }, error.Ids);
        Assert.Single(Model.Query<User>(db).FindOrFailMany(new[] { 1, 1 }));
    }

    [Fact]
    public void SupportsCustomStringPrimaryKeysAndEmptyInputs()
    {
        using var db = OpenDatabase();
        var users = Model.Query<SlugUser>(db).OrderBy("uuid").FindMany(new[] { "beta", "alpha", "missing" });
        Assert.Equal(new object?[] { "alpha", "beta" }, users.Select(user => user.GetKey()));
        var error = Assert.Throws<ModelNotFoundException>(() => Model.Query<SlugUser>(db).FindOrFailMany(new[] { "alpha", "gamma" }));
        Assert.Equal(new object?[] { "gamma" }, error.Ids);
        using var closed = new SqliteConnection("Data Source=:memory:");
        Assert.Empty(Model.Query<User>(closed).FindMany(Array.Empty<int>()));
        Assert.Empty(Model.Query<User>(closed).FindOrFailMany(Array.Empty<int>()));
    }

    [Fact]
    public void ReturnsAnEmptyUnsavedModelWhenFindOrNewMisses()
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        var query = Model.Query<User>(db).WithCasts(new Dictionary<string, string> { ["flag"] = "bool" });
        query.EventDispatcher = events;
        var user = query.FindOrNew(99);
        Assert.False(user.Exists);
        Assert.Null(user.GetKey());
        Assert.Empty(user.GetAttributes());
        Assert.Same(events, user.EventDispatcher);
        user["flag"] = 0;
        Assert.Equal(false, user["flag"]);
        Assert.True(Model.Query<User>(db).FindOrNew(1).Exists);
    }

    [Fact]
    public void RunsFallbackFactoriesOnlyWhenNoRowMatches()
    {
        using var db = OpenDatabase();
        var fallback = new User();
        Assert.Same(fallback, Model.Query<User>(db).FindOr(99, () => fallback));
        Assert.Same(fallback, Model.Query<User>(db).Where("id", 99).FirstOr(() => fallback));
        Assert.True(Model.Query<User>(db).FindOr(1, () => throw new InvalidOperationException()).Exists);
        Assert.True(Model.Query<User>(db).Where("id", 1).FirstOr(() => throw new InvalidOperationException()).Exists);
    }

    [Fact]
    public void SoleDistinguishesNoRowsOneRowAndMultipleRows()
    {
        using var db = OpenDatabase();
        Assert.Equal(1L, Model.Query<User>(db).Where("name", "Alice").Sole().GetKey());
        Assert.Equal(1L, Model.Query<User>(db).FindSole(1).GetKey());
        Assert.Equal(typeof(User), Assert.Throws<ModelNotFoundException>(() => Model.Query<User>(db).Where("id", 99).Sole()).ModelType);
        var multiple = Assert.Throws<MultipleRecordsFoundException>(() => Model.Query<User>(db).WithTrashed().Sole());
        Assert.Equal(2, multiple.Count);
    }

    [Fact]
    public void FirstOrNewReturnsExistingRowsWithoutEvaluatingDefaultValues()
    {
        using var db = OpenDatabase();
        var user = Model.Query<User>(db).FirstOrNew(new Dictionary<string, object?> { ["name"] = "Alice" },
            () => throw new InvalidOperationException());
        Assert.True(user.Exists);
        Assert.Equal(1L, user.GetKey());
        Assert.True(user.IsClean());
    }

    [Fact]
    public void FirstOrNewMergesAndGuardsValuesWithoutSaving()
    {
        using var db = OpenDatabase();
        var calls = 0;
        var query = Model.Query<User>(db).WithCasts(new Dictionary<string, string> { ["flag"] = "bool" });
        var user = query.FirstOrNew(new Dictionary<string, object?> { ["name"] = "Missing" }, () =>
        {
            calls++;
            return new Dictionary<string, object?> { ["name"] = "Override", ["flag"] = "0", ["secret"] = "guarded" };
        });
        Assert.Equal(1, calls);
        Assert.False(user.Exists);
        Assert.False(user.WasRecentlyCreated);
        Assert.Null(user.GetKey());
        Assert.Equal("Override", user["name"]);
        Assert.Equal(false, user["flag"]);
        Assert.False(user.GetAttributes().ContainsKey("secret"));
        Assert.Equal(2, Model.Query<User>(db).Count());
    }

    [Fact]
    public void FirstOrNewAssignsRelationshipKeysAndPolymorphicTypes()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var post = user.HasMany<Post>(db).Inverse("user").FirstOrNew(
            new Dictionary<string, object?> { ["title"] = "New" }, new Dictionary<string, object?> { ["user_id"] = 99 });
        Assert.False(post.Exists);
        Assert.Equal(1L, post["user_id"]);
        Assert.Same(user, post.GetRelation("user"));
        Assert.Equal(4, Model.Query<Post>(db).Count());
        Assert.True(post.Save(db));
        Assert.True(post.WasRecentlyCreated);
        var comment = post.MorphMany<Comment>(db, "commentable").FirstOrNew(new Dictionary<string, object?> { ["body"] = "Draft" });
        Assert.False(comment.Exists);
        Assert.Equal(post.GetKey(), comment["commentable_id"]);
        Assert.Equal("post", comment["commentable_type"]);
        Assert.Equal(0, Model.Query<Comment>(db).Count());
    }

    [Fact]
    public void BulkFindUsesCallerOwnedTransactions()
    {
        using var db = OpenDatabase();
        using var transaction = db.BeginTransaction();
        var user = Model.Find<User>(db, 3, transaction)!;
        user["name"] = "Changed";
        user.Save(db, transaction);
        var found = Model.Query<User>(db, transaction).FindOrFailMany(new[] { 3 });
        Assert.Equal("Changed", Assert.Single(found)["name"]);
        transaction.Rollback();
        Assert.Equal("Carol", Model.Find<User>(db, 3)!["name"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, flag INTEGER, deleted_at TEXT); " +
            "CREATE TABLE slug_users (uuid TEXT PRIMARY KEY, name TEXT); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, title TEXT); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, commentable_id INTEGER, commentable_type TEXT, body TEXT); " +
            "INSERT INTO users VALUES (1,'Alice',1,NULL),(2,'Bob',0,'2026-01-01'),(3,'Carol',0,NULL); " +
            "INSERT INTO slug_users VALUES ('alpha','A'),('beta','B'); " +
            "INSERT INTO posts VALUES (1,1,'First'),(2,1,'Second'),(3,3,'Third'),(4,2,'Fourth')";
        command.ExecuteNonQuery();
        return db;
    }
}
