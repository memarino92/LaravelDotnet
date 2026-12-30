using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// EloquentLazyEagerLoadingTest::testItBasic, collection/model LoadMissing tests,
// including cached nested relations and MorphTo owners of different types.
public sealed class LazyEagerLoadingTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed class Country : Model { public override bool Timestamps => false; }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        public override string MorphClass => "post";
    }
    private sealed class Video : Model
    {
        public override bool Timestamps => false;
        public override string MorphClass => "video";
    }
    private sealed class Comment : Model { public override bool Timestamps => false; }
    private sealed class Tag : Model { public override bool Timestamps => false; }
    private sealed class Image : Model { public override bool Timestamps => false; }
    private sealed class Activity : Model { public override bool Timestamps => false; }
    private sealed class TrapUser : Model
    {
        public override string Table => "users";
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors =>
            new Dictionary<string, ModelAttribute> { ["posts"] = new(Get: _ => throw new InvalidOperationException("Unexpected attribute access")) };
    }

    [Fact]
    public void LoadsExistingInstancesWithoutRefetchingTheirAttributes()
    {
        using var inner = OpenDatabase();
        var users = Model.Query<User>(inner).OrderBy("id").Get();
        users[0]["name"] = "Edited";
        using var db = new CountingDbConnection(inner);
        var loaded = Model.Query<User>(db).Where("id", -1).WithHasMany<Post>("posts").Load(users);
        Assert.Same(users, loaded);
        Assert.Equal(1, db.ReaderCount);
        Assert.Equal(2, Assert.IsType<Post[]>(users[0].GetRelation("posts")).Length);
        Assert.Single(Assert.IsType<Post[]>(users[1].GetRelation("posts")));
        Assert.Empty(Assert.IsType<Post[]>(users[2].GetRelation("posts")));
        Assert.Equal("Edited", users[0]["name"]);
        Assert.Equal("Alice", users[0].GetOriginal("name"));
        Assert.True(users[0].IsDirty("name"));
    }

    [Fact]
    public void LoadsOnlyMissingRootsAndExplicitLoadRefreshesCachedRelations()
    {
        using var inner = OpenDatabase();
        var users = Model.Query<User>(inner).OrderBy("id").Get();
        var cached = new[] { new Post() };
        users[0].SetRelation("posts", cached);
        users[2].SetRelation("posts", Array.Empty<Post>());
        using var db = new CountingDbConnection(inner);
        var query = Model.Query<User>(db).WithHasMany<Post>("posts");
        Assert.Same(users, query.LoadMissing(users));
        Assert.Equal(1, db.ReaderCount);
        Assert.Same(cached, users[0].GetRelation("posts"));
        Assert.Single(Assert.IsType<Post[]>(users[1].GetRelation("posts")));
        query.LoadMissing(users);
        Assert.Equal(1, db.ReaderCount);
        query.Load(users);
        Assert.Equal(2, db.ReaderCount);
        Assert.NotSame(cached, users[0].GetRelation("posts"));
        Assert.Equal(2, Assert.IsType<Post[]>(users[0].GetRelation("posts")).Length);
    }

    [Fact]
    public void PreservesLoadedNullOwners()
    {
        using var inner = OpenDatabase();
        var posts = Model.Query<Post>(inner).OrderBy("id").Get();
        posts[0].SetRelation("user", null);
        using var db = new CountingDbConnection(inner);
        Model.Query<Post>(db).WithBelongsTo<User>("user").LoadMissing(posts);
        Assert.Equal(1, db.ReaderCount);
        Assert.Null(posts[0].GetRelation("user"));
        Assert.IsType<User>(posts[1].GetRelation("user"));
        Assert.Null(posts[3].GetRelation("user"));
    }

    [Fact]
    public void BatchesMissingNestedRelationsAcrossCachedAndNewRoots()
    {
        using var inner = OpenDatabase();
        var users = Model.Query<User>(inner).Where("id", "<=", 2).OrderBy("id").Get();
        users[0].Load(inner, query => query.WithHasMany<Post>("posts"));
        var cached = Assert.IsType<Post[]>(users[0].GetRelation("posts"));
        using var db = new CountingDbConnection(inner);
        var query = Model.Query<User>(db).WithHasMany<Post>("posts", configure: posts => posts.WithHasMany<Comment>("comments"));
        query.LoadMissing(users);
        Assert.Equal(2, db.ReaderCount);
        Assert.Same(cached, users[0].GetRelation("posts"));
        Assert.All(users.SelectMany(user => Assert.IsType<Post[]>(user.GetRelation("posts"))),
            post => Assert.True(post.RelationLoaded("comments")));
        query.LoadMissing(users);
        Assert.Equal(2, db.ReaderCount);
    }

    [Fact]
    public void KeepsCachedNestedCollectionsAndAvoidsAttributeAccessors()
    {
        using var inner = OpenDatabase();
        var posts = Model.Query<Post>(inner).Where("user_id", 1).OrderBy("id").Get();
        var cached = new[] { new Comment() };
        posts[0].SetRelation("comments", cached);
        var user = Model.Hydrate<TrapUser>(new Dictionary<string, object?> { ["id"] = 1L });
        user.SetRelation("posts", posts);
        using var db = new CountingDbConnection(inner);
        user.LoadMissing(db, query => query.WithHasMany<Post>("posts", foreignKey: "user_id",
            configure: related => related.WithHasMany<Comment>("comments")));
        Assert.Equal(1, db.ReaderCount);
        Assert.Same(cached, posts[0].GetRelation("comments"));
        Assert.Equal("Second", Assert.Single(Assert.IsType<Comment[]>(posts[1].GetRelation("comments")))["body"]);
    }

    [Fact]
    public void RepeatedNestedRelationNamesRemainSeparateAndRegistrationsReplaceEarlierOnes()
    {
        using var inner = OpenDatabase();
        var user = Model.Find<User>(inner, 3)!;
        using var db = new CountingDbConnection(inner);
        user.LoadMissing(db, query => query.WithBelongsTo<User>("manager", "manager_id",
            configure: owner => owner.WithBelongsTo<User>("manager", "manager_id")));
        Assert.Equal(2, db.ReaderCount);
        var manager = Assert.IsType<User>(user.GetRelation("manager"));
        Assert.Equal(2L, manager.GetKey());
        Assert.Equal(1L, Assert.IsType<User>(manager.GetRelation("manager")).GetKey());
        var alice = Model.Find<User>(inner, 1)!;
        Model.Query<User>(db).WithHasMany<Post>("posts", configure: posts => posts.Where("id", 1))
            .WithHasMany<Post>("posts", configure: posts => posts.Where("id", 2)).Load(alice);
        Assert.Equal(3, db.ReaderCount);
        Assert.Equal(2L, Assert.Single(Assert.IsType<Post[]>(alice.GetRelation("posts"))).GetKey());
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 4)]
    public void LoadsMissingNestedMorphRelationsForDifferentOwnerTypes(bool preloadOwners, int queries)
    {
        using var inner = OpenDatabase();
        var types = new MorphMap().Register<Post>().Register<Video>();
        var initial = Model.Query<Activity>(inner).OrderBy("id");
        if (preloadOwners) initial.WithMorphTo("subject", types);
        var activities = initial.Get();
        var cached = preloadOwners ? activities[0].GetRelation("subject") : null;
        using var db = new CountingDbConnection(inner);
        Model.Query<Activity>(db).WithMorphTo("subject", types, configure: options =>
        {
            options.Constrain<Post>(post => post.WithMorphMany<Image>("images", "imageable"));
            options.Constrain<Video>(video => video.WithMorphMany<Image>("images", "imageable"));
        }).LoadMissing(activities);
        Assert.Equal(queries, db.ReaderCount);
        var post = Assert.IsType<Post>(activities[0].GetRelation("subject"));
        var video = Assert.IsType<Video>(activities[1].GetRelation("subject"));
        if (preloadOwners) Assert.Same(cached, post);
        Assert.Same(post, activities[2].GetRelation("subject"));
        Assert.Equal("Post image", Assert.Single(Assert.IsType<Image[]>(post.GetRelation("images")))["name"]);
        Assert.Equal("Video image", Assert.Single(Assert.IsType<Image[]>(video.GetRelation("images")))["name"]);
    }

    [Fact]
    public void PreservesPivotModelsWhileLoadingMissingChildren()
    {
        using var inner = OpenDatabase();
        var users = Model.Query<User>(inner).OrderBy("id").WithBelongsToMany<Tag>("tags").Get();
        var tags = Assert.IsType<Tag[]>(users[0].GetRelation("tags"));
        var pivot = tags[1].GetRelation("pivot");
        using var db = new CountingDbConnection(inner);
        Model.Query<User>(db).WithBelongsToMany<Tag>("tags", configure: tag => tag.WithHasMany<Comment>("notes", foreignKey: "tag_id"))
            .LoadMissing(users);
        Assert.Equal(1, db.ReaderCount);
        Assert.Same(tags, users[0].GetRelation("tags"));
        Assert.Same(pivot, tags[1].GetRelation("pivot"));
        Assert.Equal(1L, Assert.IsType<Pivot>(pivot)["user_id"]);
        Assert.Equal(2L, Assert.IsType<Pivot>(Assert.Single(Assert.IsType<Tag[]>(users[1].GetRelation("tags"))).GetRelation("pivot"))["user_id"]);
        Assert.Single(Assert.IsType<Comment[]>(tags[1].GetRelation("notes")));
    }

    [Fact]
    public void SupportsThroughLoadersAndCallerTransactions()
    {
        using var inner = OpenDatabase();
        var country = Model.Find<Country>(inner, 1)!;
        using var db = new CountingDbConnection(inner);
        country.LoadMissing(db, query => query.WithHasManyThrough<Post, User>("posts",
            configure: post => post.WithHasMany<Comment>("comments")));
        Assert.Equal(2, db.ReaderCount);
        Assert.Equal(3, Assert.IsType<Post[]>(country.GetRelation("posts")).Length);
        var user = Model.Find<User>(inner, 1)!;
        using (var transaction = inner.BeginTransaction())
        {
            var post = new Post();
            post["user_id"] = 1L;
            post["title"] = "Transactional";
            post.Save(inner, transaction);
            Assert.Same(user, user.Load(inner, query => query.WithHasMany<Post>("posts"), transaction));
            Assert.Equal(3, Assert.IsType<Post[]>(user.GetRelation("posts")).Length);
            transaction.Rollback();
        }
        user.Load(inner, query => query.WithHasMany<Post>("posts"));
        Assert.Equal(2, Assert.IsType<Post[]>(user.GetRelation("posts")).Length);
    }

    [Fact]
    public void EmptyInputsAndLoadedNullRelationsDoNotQuery()
    {
        using var closed = new SqliteConnection("Data Source=:memory:");
        var query = Model.Query<User>(closed).WithHasMany<Post>("posts");
        Assert.Empty(query.Load(Array.Empty<User>()));
        Assert.Empty(query.LoadMissing(Array.Empty<User>()));
        var user = new User();
        user.SetRelation("posts", null);
        Assert.Same(user, query.LoadMissing(user));
        Assert.Null(user.GetRelation("posts"));
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE countries (id INTEGER PRIMARY KEY); " +
            "CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, manager_id INTEGER, country_id INTEGER); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, title TEXT); " +
            "CREATE TABLE comments (id INTEGER PRIMARY KEY, post_id INTEGER, tag_id INTEGER, body TEXT); " +
            "CREATE TABLE tags (id INTEGER PRIMARY KEY); CREATE TABLE tag_user (user_id INTEGER, tag_id INTEGER); " +
            "CREATE TABLE videos (id INTEGER PRIMARY KEY); CREATE TABLE images (id INTEGER PRIMARY KEY, imageable_id INTEGER, imageable_type TEXT, name TEXT); " +
            "CREATE TABLE activities (id INTEGER PRIMARY KEY, subject_id INTEGER, subject_type TEXT); " +
            "INSERT INTO countries VALUES (1),(2); INSERT INTO users VALUES (1,'Alice',NULL,1),(2,'Bob',1,1),(3,'Carol',2,2); " +
            "INSERT INTO posts VALUES (1,1,'First'),(2,1,'Second'),(3,2,'Third'),(4,NULL,'Orphan'); " +
            "INSERT INTO comments VALUES (1,1,NULL,'First'),(2,2,NULL,'Second'),(3,3,NULL,'Third'),(4,NULL,1,'Tag one'),(5,NULL,2,'Tag two'); " +
            "INSERT INTO tags VALUES (1),(2); INSERT INTO tag_user VALUES (1,1),(1,2),(2,2); " +
            "INSERT INTO videos VALUES (1); INSERT INTO images VALUES (1,1,'post','Post image'),(2,1,'video','Video image'); " +
            "INSERT INTO activities VALUES (1,1,'post'),(2,1,'video'),(3,1,'post')";
        command.ExecuteNonQuery();
        return db;
    }
}
