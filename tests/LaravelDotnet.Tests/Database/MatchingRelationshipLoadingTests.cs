using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentIntegrationTest::testWithWhereHasOnSelfReferencing* and
// testWithWhereHasWithSpecificColumnsAndCallback; through-of-many testWithHasNested.
public sealed class MatchingRelationshipLoadingTests
{
    private sealed class User : Model
    {
        public override bool Timestamps => false;
        public override string MorphClass => "user";
    }
    private sealed class Country : Model { public override bool Timestamps => false; }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }

    [Fact]
    public void SharedManyCallbackFiltersParentsAndLoadsOnlyMatchingChildrenInTwoQueries()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var users = Model.Query<User>(db).WithWhereHas<Post>("published:id,user_id,title",
            query => query.Where("live", 1), "user_id", count: 2).Get();
        var user = Assert.Single(users);
        Assert.Equal(2L, user.GetKey());
        var posts = Assert.IsType<Post[]>(user.GetRelation("published"));
        Assert.Equal(3, posts.Length); // Count threshold is a parent filter, not an eager limit.
        Assert.All(posts, post => Assert.Equal(new[] { "id", "title", "user_id" }, post.GetAttributes().Keys.Order()));
        Assert.Equal(2, db.ReaderCount);
    }

    [Fact]
    public void NullCallbackAndZeroCountComparisonRetainOrdinaryEagerSemantics()
    {
        using var db = OpenDatabase();
        Assert.Equal(new object?[] { 1L, 2L }, Model.Query<User>(db).WithWhereHasMany<Post>("posts", foreignKey: "user_id")
            .OrderBy("id").Get().Select(user => user.GetKey()));
        var missing = Model.Query<User>(db).WithWhereHasMany<Post>("posts", query => query.Where("live", 1),
            "user_id", comparison: "=", count: 0).OrderBy("id").Get();
        Assert.Equal(new object?[] { 3L, 4L }, missing.Select(user => user.GetKey()));
        Assert.All(missing, user => Assert.Empty(Assert.IsType<Post[]>(user.GetRelation("posts"))));
    }

    [Fact]
    public void SelfReferencingManyAndOwnerRelationshipsUseTheirOwnAliasesAndProjection()
    {
        using var db = OpenDatabase();
        var roots = Model.Query<User>(db).WithWhereHasMany<User>("children", query => query.Where("email", "abigail"), "parent_id").Get();
        Assert.Equal(1L, Assert.Single(roots).GetKey());
        Assert.Equal(2L, Assert.Single(Assert.IsType<User[]>(roots[0].GetRelation("children"))).GetKey());
        var children = Model.Query<User>(db).WithWhereHasBelongsTo<User>("parent:id,email",
            query => query.Where("email", "taylor"), "parent_id").OrderBy("id").Get();
        Assert.Equal(new object?[] { 2L, 3L }, children.Select(user => user.GetKey()));
        Assert.All(children, child =>
        {
            var parent = Assert.IsType<User>(child.GetRelation("parent"));
            Assert.Equal("taylor", parent["email"]);
            Assert.Equal(new[] { "email", "id" }, parent.GetAttributes().Keys.Order());
        });
    }

    [Fact]
    public void SelfReferencingPivotCallbackConstrainsFilteringAndLoadedPivotMembership()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WithWhereHasBelongsToMany<User>("friends:id,email", relation =>
        {
            relation.Where("email", "abigail"); relation.WherePivot("active", 1);
        }, "friend_user", "user_id", "friend_id").Get();
        Assert.Equal(1L, Assert.Single(users).GetKey());
        var friend = Assert.Single(Assert.IsType<User[]>(users[0].GetRelation("friends")));
        Assert.Equal("abigail", friend["email"]);
        Assert.Equal(new[] { "email", "id" }, friend.GetAttributes().Keys.Order());
        Assert.NotNull(friend.GetRelation("pivot"));
    }

    [Fact]
    public void SingularAndThroughHelpersRetainOneOfManyWinnerConstraints()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WithWhereHasOne<Post>("latest", query =>
        {
            query.LatestOfMany(); query.Where("title", "latest");
        }, "user_id").Get();
        Assert.Equal(2L, Assert.Single(users).GetKey());
        Assert.Equal(6L, Assert.IsType<Post>(users[0].GetRelation("latest")).GetKey());
        var countries = Model.Query<Country>(db).WithWhereHasOneThrough<Post, User>("latest", relation =>
        {
            relation.LatestOfMany(); relation.Where("posts.title", "latest");
        }).Get();
        Assert.Equal(1L, Assert.Single(countries).GetKey());
        Assert.Equal(6L, Assert.IsType<Post>(countries[0].GetRelation("latest")).GetKey());
        var many = Model.Query<Country>(db).WithWhereHasManyThrough<Post, User>("posts",
            relation => relation.Where("posts.live", 1)).Get();
        Assert.Equal(4, Assert.IsType<Post[]>(Assert.Single(many).GetRelation("posts")).Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MorphChildHelpersFilterAndLoadOnlyTheMatchingDiscriminator(bool one)
    {
        using var db = OpenDatabase();
        var query = Model.Query<User>(db);
        if (one) query.WithWhereHasMorphOne<Post>("comments", "commentable", related => related.LatestOfMany());
        else query.WithWhereHasMorphMany<Post>("comments", "commentable", related => related.Where("live", 1));
        var user = Assert.Single(query.Get());
        Assert.Equal(1L, user.GetKey());
        if (one) Assert.Equal(2L, Assert.IsType<Post>(user.GetRelation("comments")).GetKey());
        else Assert.Equal(1L, Assert.Single(Assert.IsType<Post[]>(user.GetRelation("comments"))).GetKey());
    }

    [Fact]
    public void MorphPivotAndInverseHelpersKeepTypeAndAttachmentFilters()
    {
        using var db = OpenDatabase();
        var user = Assert.Single(Model.Query<User>(db).WithWhereHasMorphToMany<Post>("tagged", "taggable",
            relation => relation.WherePivot("active", 1), "taggables", "taggable_id", "post_id").Get());
        Assert.Equal(1L, user.GetKey());
        Assert.Equal(1L, Assert.Single(Assert.IsType<Post[]>(user.GetRelation("tagged"))).GetKey());
        var post = Assert.Single(Model.Query<Post>(db).WithWhereHasMorphedByMany<User>("owners", "taggable",
            relation => relation.WherePivot("active", 1), "taggables", "post_id", "taggable_id").Get());
        Assert.Equal(1L, post.GetKey());
        Assert.Equal(1L, Assert.Single(Assert.IsType<User[]>(post.GetRelation("owners"))).GetKey());
    }

    [Fact]
    public void NestedLoadsPaginationAndClonesRetainSharedConstraints()
    {
        using var db = OpenDatabase();
        var query = Model.Query<User>(db).WithWhereHasMany<Post>("posts", posts =>
        {
            posts.Where("live", 1); posts.WithBelongsTo<User>("author", "user_id");
        }, "user_id");
        var page = query.Clone().OrderBy("id").Paginate(1, 2);
        Assert.Equal(2, page.Total);
        var user = Assert.Single(page.Items);
        Assert.Equal(2L, user.GetKey());
        Assert.All(Assert.IsType<Post[]>(user.GetRelation("posts")), post =>
            Assert.Equal(user.GetKey(), Assert.IsType<User>(post.GetRelation("author")).GetKey()));
        Assert.Equal(2, query.Get().Count);
    }

    [Fact]
    public void InvalidSelectionsAreRejectedBeforeMutatingTheParentQuery()
    {
        using var db = OpenDatabase();
        var query = Model.Query<User>(db);
        var sql = query.QueryBuilder.ToSql();
        Assert.Throws<ArgumentException>(() => query.WithWhereHasMany<Post>("posts:"));
        Assert.Throws<ArgumentException>(() => query.WithWhereHasMany<Post>("posts:id,,title"));
        Assert.Equal(sql, query.QueryBuilder.ToSql());
    }

    [Fact]
    public void FilteringAndEagerReadsUseTheCallerTransaction()
    {
        using var db = OpenDatabase();
        using (var transaction = db.BeginTransaction())
        {
            Model.Find<Post>(db, 1, transaction)!.Delete(db, transaction);
            var users = Model.Query<User>(db, transaction).WithWhereHasMany<Post>("posts", posts => posts.Where("live", 1), "user_id").Get();
            Assert.Equal(2L, Assert.Single(users).GetKey());
            Assert.Equal(3, Assert.IsType<Post[]>(users[0].GetRelation("posts")).Length);
            transaction.Rollback();
        }
        Assert.Equal(2, Model.Query<User>(db).WithWhereHasMany<Post>("posts", posts => posts.Where("live", 1), "user_id").Get().Count);
    }

    [Fact]
    public void OwnerCacheAliasDoesNotChangeTheConventionalForeignKey()
    {
        using var db = OpenDatabase();
        var posts = Model.Query<Post>(db).WithWhereHasBelongsTo<User>("author", owner => owner.Where("email", "abigail")).Get();
        Assert.Equal(3, posts.Count);
        Assert.All(posts, post => Assert.Equal("abigail", Assert.IsType<User>(post.GetRelation("author"))["email"]));
    }

    [Fact]
    public void ZeroCountSingularLoadingRetainsConfiguredDefaultModels()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WithWhereHasOne<Post>("latest", posts => posts.LatestOfMany(), "user_id",
            comparison: "=", count: 0, defaultModel: ModelDefault<Post>.WithAttributes(new Dictionary<string, object?> { ["title"] = "Fallback" })).Get();
        Assert.Equal(2, users.Count);
        Assert.All(users, user =>
        {
            var post = Assert.IsType<Post>(user.GetRelation("latest"));
            Assert.False(post.Exists);
            Assert.Equal("Fallback", post["title"]);
            Assert.Equal(user.GetKey(), post["user_id"]);
        });
    }

    [Fact]
    public void EagerOrConditionsAreGroupedUnderTheSelectedParentKeys()
    {
        using var db = OpenDatabase();
        var events = new LaravelDotnet.Events.EventDispatcher();
        var retrieved = 0;
        events.Listen("eloquent.retrieved: " + typeof(Post).FullName, _ => { retrieved++; });
        var query = Model.Query<User>(db);
        query.EventDispatcher = events;
        var users = query.Where("id", 1).WithWhereHasMany<Post>("posts", posts =>
            posts.QueryBuilder.Where("title", "first").OrWhere("live", 1), "user_id").Get();
        Assert.Equal(1L, Assert.Single(users).GetKey());
        Assert.Single(Assert.IsType<Post[]>(users[0].GetRelation("posts")));
        Assert.Equal(1, retrieved);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE countries (id INTEGER PRIMARY KEY);
            INSERT INTO countries VALUES (1),(2);
            CREATE TABLE users (id INTEGER PRIMARY KEY, email TEXT, parent_id INTEGER, country_id INTEGER);
            INSERT INTO users VALUES (1,'taylor',NULL,1),(2,'abigail',1,1),(3,'foo',1,2),(4,'empty',NULL,2);
            CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, title TEXT, live INTEGER,
                commentable_id INTEGER, commentable_type TEXT, deleted_at TEXT);
            INSERT INTO posts VALUES (1,1,'first',1,1,'user',NULL),(2,1,'bad',0,1,'user',NULL),
                (3,2,'good',1,1,'other',NULL),(4,3,'deleted',1,NULL,NULL,'2020-01-01'),
                (5,2,'old',1,NULL,NULL,NULL),(6,2,'latest',1,NULL,NULL,NULL);
            CREATE TABLE friend_user (user_id INTEGER, friend_id INTEGER, active INTEGER);
            INSERT INTO friend_user VALUES (1,2,1),(1,3,1),(2,3,0);
            CREATE TABLE taggables (taggable_id INTEGER, taggable_type TEXT, post_id INTEGER, active INTEGER);
            INSERT INTO taggables VALUES (1,'user',1,1),(1,'other',2,1),(2,'user',3,0);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
