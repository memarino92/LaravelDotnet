using LaravelDotnet.Database.Eloquent;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class EloquentModelTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed record Money(decimal Amount);
    private sealed class MoneyCast : IAttributeCast
    {
        public object? Get(Model model, string key, object? value, IReadOnlyDictionary<string, object?> attributes) =>
            value is null ? null : new Money(Convert.ToDecimal(value) / 100);
        public object? Set(Model model, string key, object? value, IReadOnlyDictionary<string, object?> attributes) =>
            value is null ? null : checked((long)(((Money)value).Amount * 100));
    }
    private sealed class MoneyUser : Model
    {
        protected override IReadOnlyDictionary<string, IAttributeCast> CustomCasts =>
            new Dictionary<string, IAttributeCast> { ["balance"] = new MoneyCast() };
    }

    [Fact]
    public void ReadsAndWritesCustomAttributeCasts()
    {
        var user = new MoneyUser();
        user.SetRawAttributes(new Dictionary<string, object?> { ["balance"] = 125L }, sync: true);
        Assert.Equal(new Money(1.25m), user["balance"]);
        user["balance"] = new Money(1.25m);
        Assert.True(user.IsClean());
        user["balance"] = new Money(2.5m);
        Assert.Equal(250L, user.GetAttributes()["balance"]);
        Assert.Equal(new Money(1.25m), user.GetOriginal("balance"));
        Assert.True(user.IsDirty("balance"));
        user["balance"] = null;
        Assert.Null(user["balance"]);
    }

    [Fact]
    public void PreservesCachedMutationsWhenAnotherAttributeIsAssigned()
    {
        var user = new AddressUser();
        user["street"] = "Original";
        user.SyncOriginal();
        Assert.IsType<Address>(user["address"]).Street = "Changed";
        user["other"] = "value";
        Assert.Equal("Changed", user.GetAttributes()["street"]);
        Assert.True(user.IsDirty("street"));
        var json = new JsonUser();
        json["options"] = new Dictionary<string, object?> { ["enabled"] = true };
        json.SyncOriginalAttribute("options");
        Assert.True(json.IsClean("options"));
        Assert.IsType<string>(json.GetOriginal()["options"]);
    }

    [Fact]
    public void SkipsWritesWhenAnUpdatingListenerRestoresOriginalValues()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        new LaravelDotnet.Database.SqliteSchemaBuilder(db).Create("users", table => { table.Id(); table.String("name"); });
        var user = new User();
        user["name"] = "Original";
        user.Save(db);
        var dispatcher = new LaravelDotnet.Events.EventDispatcher();
        dispatcher.Listen("eloquent.updating: " + typeof(User).FullName,
            (Action<LaravelDotnet.Events.EventContext>)(_ => user["name"] = user.GetOriginal("name")));
        var updated = false;
        dispatcher.Listen("eloquent.updated: " + typeof(User).FullName,
            (Action<LaravelDotnet.Events.EventContext>)(_ => updated = true));
        user.EventDispatcher = dispatcher;
        user["name"] = "Changed";
        Assert.True(user.Save(db));
        Assert.False(updated);
        Assert.True(user.IsClean());
        Assert.Equal("Original", Model.Find<User>(db, user.GetKey()!)!["name"]);
    }
    private sealed class SoftUser : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }

    [Fact]
    public void SoftDeletesRestoresAndPermanentlyDeletesModels()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        new LaravelDotnet.Database.SqliteSchemaBuilder(db).Create("users", table => { table.Id(); table.SoftDeletes(); });
        var user = new SoftUser();
        user.Save(db);
        user.Delete(db);
        Assert.True(user.Exists);
        Assert.True(user.Trashed());
        Assert.Null(Model.Find<SoftUser>(db, user.GetKey()!));
        var query = Model.Query<SoftUser>(db);
        Assert.Equal(0L, query.Count());
        Assert.Equal(1L, query.WithTrashed().Count());
        Assert.Equal(1L, query.OnlyTrashed().Count());
        Assert.Equal(0L, query.WithoutTrashed().Count());
        Assert.True(user.Restore(db));
        Assert.False(user.Trashed());
        Assert.NotNull(Model.Find<SoftUser>(db, user.GetKey()!));
        Assert.True(user.ForceDelete(db));
        Assert.False(user.Exists);
        Assert.Equal(0L, Model.Query<SoftUser>(db).WithTrashed().Count());
    }

    [Fact]
    public void PaginatesTypedModelsWithEagerLoadedRelations()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new LaravelDotnet.Database.SqliteSchemaBuilder(db);
        schema.Create("users", table => { table.Id(); table.String("name"); });
        schema.Create("posts", table => { table.Id(); table.Integer("user_id"); table.String("title"); });
        using var command = db.CreateCommand();
        command.CommandText = "insert into users values (1,'A'), (2,'B'), (3,'C'); insert into posts values (1,3,'Third')";
        command.ExecuteNonQuery();
        var page = Model.Query<User>(db).OrderBy("id").WithHasMany<Post>("posts").Paginate(2, 2);
        Assert.Equal(3, page.Total);
        Assert.Equal(2, page.LastPage);
        var user = Assert.Single(page.Items);
        Assert.True(user.Exists);
        Assert.Equal("C", user["name"]);
        Assert.Equal("Third", Assert.Single(Assert.IsType<Post[]>(user["posts"]))["title"]);
        using var json = System.Text.Json.JsonDocument.Parse(page.ToJson());
        Assert.Equal("C", json.RootElement.GetProperty("data")[0].GetProperty("name").GetString());
        var empty = Model.Query<User>(db).Where("name", "missing").Paginate();
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.Total);
    }

    [Fact]
    public void UsesModelVisibilityInStandardJsonSerializationAndPages()
    {
        var user = new User();
        user["name"] = "Taylor";
        user["password"] = "secret";
        user.MakeHidden("password");
        user.SetRelation("posts", new[] { new Post() });
        using (var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(user)))
        {
            Assert.Equal("Taylor", json.RootElement.GetProperty("name").GetString());
            Assert.False(json.RootElement.TryGetProperty("password", out _));
            Assert.False(json.RootElement.TryGetProperty("Exists", out _));
            Assert.Equal(1, json.RootElement.GetProperty("posts").GetArrayLength());
        }
        var page = new LaravelDotnet.Pagination.LengthAwarePaginator<User>([user], 1, 15);
        using var paged = System.Text.Json.JsonDocument.Parse(page.ToJson());
        Assert.Equal("Taylor", paged.RootElement.GetProperty("data")[0].GetProperty("name").GetString());
        Assert.False(paged.RootElement.GetProperty("data")[0].TryGetProperty("password", out _));
    }
    private sealed class RoutablePost : Model
    {
        public override string Table => "posts";
        public override string RouteKeyName => "slug";
        public override bool Timestamps => false;
    }

    [Fact]
    public async Task ResolvesEloquentRouteKeysAndExplicitBindingFields()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        new LaravelDotnet.Database.SqliteSchemaBuilder(db).Create("posts", table => { table.Id(); table.String("slug"); });
        var post = new RoutablePost();
        post["slug"] = "first-post";
        post.Save(db);
        LaravelDotnet.Routing.IUrlRoutable routable = post;
        Assert.Equal("first-post", routable.GetRouteKey());
        Assert.Equal(1L, routable.GetRouteKey("id"));
        var resolver = new EloquentRouteModelResolver<RoutablePost>(db);
        Assert.Equal(1L, (await resolver.ResolveAsync("first-post", null, CancellationToken.None))!.GetKey());
        Assert.Equal("first-post", (await resolver.ResolveAsync("1", "id", CancellationToken.None))!["slug"]);
        Assert.Null(await resolver.ResolveAsync("missing", null, CancellationToken.None));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => resolver.ResolveAsync("1", "id", cancelled.Token));
    }
    private sealed class Address { public string Street { get; set; } = ""; }
    private sealed class AddressUser : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["address"] = new(Get: _ => new Address { Street = (string?)GetAttribute("street") ?? "" },
                Set: value => new Dictionary<string, object?> { ["street"] = ((Address)value!).Street }, Cache: true)
        };
    }

    [Fact]
    public void PersistsChangesInsideCachedValueObjects()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        new LaravelDotnet.Database.SqliteSchemaBuilder(db).Create("users", table => { table.Id(); table.String("street"); });
        var user = new AddressUser();
        user["street"] = "Original";
        user.Save(db);
        var address = Assert.IsType<Address>(user["address"]);
        address.Street = "Changed";
        Assert.True(user.IsDirty("street"));
        Assert.Same(address, user["address"]);
        user.Save(db);
        Assert.True(user.IsClean());
        Assert.Equal("Changed", Model.Find<AddressUser>(db, user.GetKey()!)!["street"]);
    }
    private sealed class CompositeAccessorUser : Model
    {
        public int Reads { get; private set; }
        protected override IReadOnlyCollection<string> Appends => ["full_name"];
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["full_name"] = new(Get: _ =>
            {
                Reads++;
                return GetAttribute("first_name") + " " + GetAttribute("last_name");
            }, Set: value =>
            {
                var parts = ((string)value!).Split(' ', 2);
                return new Dictionary<string, object?> { ["first_name"] = parts[0], ["last_name"] = parts.Length > 1 ? parts[1] : "" };
            }, Cache: true)
        };
    }

    [Fact]
    public void MapsMultiColumnSettersAndInvalidatesAccessorCaches()
    {
        var user = new CompositeAccessorUser();
        user["full_name"] = "Taylor Otwell";
        Assert.False(user.GetAttributes().ContainsKey("full_name"));
        Assert.Equal("Taylor", user["first_name"]);
        Assert.Equal("Taylor Otwell", user["full_name"]);
        Assert.Equal("Taylor Otwell", user.ToDictionary()["full_name"]);
        Assert.Equal(1, user.Reads);
        user["first_name"] = "Changed";
        Assert.Equal("Changed Otwell", user["full_name"]);
        Assert.Equal(2, user.Reads);
        user.SetRawAttributes(new Dictionary<string, object?> { ["first_name"] = "New", ["last_name"] = "Name" });
        Assert.Equal("New Name", user["full_name"]);
        Assert.Equal(3, user.Reads);
    }
    private sealed class AccessorUser : Model
    {
        protected override IReadOnlyCollection<string> Appends => ["display_name"];
        protected override IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>
        {
            ["name"] = new(Get: value => ((string?)value)?.ToUpperInvariant(),
                Set: value => ((string?)value)?.Trim()),
            ["display_name"] = new(Get: _ => "User " + GetAttribute("name"))
        };
    }

    [Fact]
    public void AppliesAccessorsMutatorsAndAppendedVisibility()
    {
        var user = new AccessorUser();
        user["name"] = " Taylor ";
        Assert.Equal("Taylor", user.GetAttributes()["name"]);
        Assert.Equal("TAYLOR", user["name"]);
        Assert.Equal("User TAYLOR", user["display_name"]);
        Assert.Equal("User TAYLOR", user.ToDictionary()["display_name"]);
        user.MakeHidden("display_name");
        Assert.False(user.ToDictionary().ContainsKey("display_name"));
        Assert.False(user.GetAttributes().ContainsKey("display_name"));
        user.Append("name");
        Assert.Single(user.ToDictionary());
    }

    [Fact]
    public void SerializesVisibleLoadedRelationsAndStopsCircularGraphs()
    {
        var user = new User();
        user["name"] = "Taylor";
        var post = new Post();
        post["title"] = "First";
        user.SetRelation("recentPosts", new[] { post });
        post.SetRelation("author", user);
        using (var json = System.Text.Json.JsonDocument.Parse(user.ToJson()))
        {
            var child = json.RootElement.GetProperty("recent_posts")[0];
            Assert.Equal("First", child.GetProperty("title").GetString());
            var parent = child.GetProperty("author");
            Assert.Equal("Taylor", parent.GetProperty("name").GetString());
            Assert.False(parent.TryGetProperty("recent_posts", out _));
        }
        user.MakeHidden("recentPosts");
        Assert.False(user.ToDictionary().ContainsKey("recent_posts"));
        user.MakeVisible("recentPosts");
        Assert.True(user.ToDictionary().ContainsKey("recent_posts"));
        user.SetRelation("missing", null);
        Assert.Null(user.ToDictionary()["missing"]);
    }

    [Fact]
    public void EagerLoadsSharedOwnersAndCachesMissingRelations()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new LaravelDotnet.Database.SqliteSchemaBuilder(db);
        schema.Create("users", table => { table.Id(); table.String("name"); });
        schema.Create("posts", table => { table.Id(); table.Integer("user_id").Nullable(); table.String("title"); });
        using var command = db.CreateCommand();
        command.CommandText = "insert into users values (1,'Taylor'); insert into posts values (1,1,'A'), (2,1,'B'), (3,null,'C'), (4,99,'D')";
        command.ExecuteNonQuery();
        var posts = Model.Query<Post>(db).OrderBy("id").WithBelongsTo<User>("user").Get();
        Assert.All(posts, post => Assert.True(post.RelationLoaded("user")));
        Assert.Equal("Taylor", Assert.IsType<User>(posts[0]["user"])["name"]);
        Assert.Same(posts[0]["user"], posts[1]["user"]);
        Assert.Null(posts[2]["user"]);
        Assert.Null(posts[3]["user"]);
        var constrained = Model.Query<Post>(db).WithBelongsTo<User>("author", "user_id",
            configure: query => query.Where("name", "missing")).Get();
        Assert.All(constrained, post => Assert.Null(post["author"]));
    }

    [Fact]
    public void EagerLoadsChildrenAcrossMultipleParents()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new LaravelDotnet.Database.SqliteSchemaBuilder(db);
        schema.Create("users", table => { table.Id(); table.String("name"); });
        schema.Create("posts", table => { table.Id(); table.Integer("user_id"); table.String("title"); });
        foreach (var name in new[] { "A", "B", "C" })
        {
            var user = new User();
            user["name"] = name;
            user.Save(db);
            if (name != "C")
                user.HasMany<Post>(db).Create(new Dictionary<string, object?> { ["title"] = name });
        }
        var users = Model.Query<User>(db).OrderBy("id").WithHasMany<Post>("posts").Get();
        Assert.All(users, user => Assert.True(user.RelationLoaded("posts")));
        Assert.Equal("A", Assert.Single(Assert.IsType<Post[]>(users[0]["posts"]))["title"]);
        Assert.Equal("B", Assert.Single(Assert.IsType<Post[]>(users[1]["posts"]))["title"]);
        Assert.Empty(Assert.IsType<Post[]>(users[2]["posts"]));
        var filtered = Model.Query<User>(db).WithHasMany<Post>("posts", configure: query => query.Where("title", "B")).First()!;
        Assert.Empty(Assert.IsType<Post[]>(filtered["posts"]));
    }

    [Fact]
    public void ReplicatesAttributesAndLoadedRelationsWithoutPersistedIdentity()
    {
        var user = Model.Hydrate<User>(new Dictionary<string, object?>
        {
            ["id"] = 5, ["name"] = "Taylor", ["secret"] = "omit",
            ["created_at"] = "2020-01-01", ["updated_at"] = "2020-01-02"
        });
        var posts = new[] { new Post() };
        user.SetRelation("posts", posts);
        var copy = Assert.IsType<User>(user.Replicate(["secret"]));
        Assert.False(copy.Exists);
        Assert.False(copy.WasRecentlyCreated);
        Assert.Null(copy.GetKey());
        Assert.Null(copy["created_at"]);
        Assert.Null(copy["secret"]);
        Assert.Equal("Taylor", copy["name"]);
        Assert.True(copy.IsDirty("name"));
        Assert.True(copy.RelationLoaded("posts"));
        Assert.Same(posts, copy["posts"]);
        copy.UnsetRelation("posts");
        Assert.True(user.RelationLoaded("posts"));
        Assert.Throws<KeyNotFoundException>(() => copy.GetRelation("posts"));
    }

    [Fact]
    public void ReloadsFreshInstancesAndRefreshesExistingModels()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        new LaravelDotnet.Database.SqliteSchemaBuilder(db).Create("users", table => { table.Id(); table.String("name"); });
        var user = new User();
        user["name"] = "Original";
        user.Save(db);
        new LaravelDotnet.Database.SqliteQueryBuilder("users").Where("id", user.GetKey())
            .Update(db, new Dictionary<string, object?> { ["name"] = "Database" });
        user["name"] = "Unsaved";
        var fresh = Assert.IsType<User>(user.Fresh(db));
        Assert.Equal("Database", fresh["name"]);
        Assert.Equal("Unsaved", user["name"]);
        Assert.Same(user, user.Refresh(db));
        Assert.Equal("Database", user["name"]);
        Assert.True(user.IsClean());
        Assert.Null(new User().Fresh(db));
        var error = Assert.Throws<ModelNotFoundException>(() => Model.Query<User>(db).FindOrFail(99));
        Assert.Equal(typeof(User), error.ModelType);
        Assert.Equal(new object?[] { 99 }, error.Ids);
        new LaravelDotnet.Database.SqliteQueryBuilder("users").Delete(db);
        Assert.Throws<ModelNotFoundException>(() => user.Refresh(db));
    }
    private sealed class DateUser : Model
    {
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string>
        {
            ["birthday"] = "date", ["logged_at"] = "datetime", ["epoch"] = "timestamp"
        };
    }

    [Fact]
    public void CastsDatesAndNormalizesAssignedDateValues()
    {
        var user = new DateUser();
        user.SetRawAttributes(new Dictionary<string, object?>
        {
            ["birthday"] = "2020-01-02 12:34:56", ["logged_at"] = "2020-01-02 03:04:05", ["epoch"] = 0L
        }, sync: true);
        Assert.Equal(new DateTimeOffset(2020, 1, 2, 0, 0, 0, TimeSpan.Zero), user["birthday"]);
        Assert.Equal(new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero), user["logged_at"]);
        Assert.Equal(0L, user["epoch"]);
        Assert.Equal("2020-01-02T00:00:00.000000Z", user.ToDictionary()["birthday"]);
        Assert.Equal("2020-01-02T03:04:05.000000Z", user.ToDictionary()["logged_at"]);
        user["logged_at"] = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);
        Assert.Equal("2020-01-02 03:04:05", user.GetAttributes()["logged_at"]);
        Assert.True(user.IsClean("logged_at"));
        user["birthday"] = new DateOnly(2021, 2, 3);
        Assert.True(user.IsDirty("birthday"));
        user["logged_at"] = null;
        Assert.Null(user["logged_at"]);
    }
    private sealed class SerializedUser : Model
    {
        protected override IReadOnlyCollection<string> Hidden => ["password"];
        protected override IReadOnlyDictionary<string, string> Casts =>
            new Dictionary<string, string> { ["active"] = "boolean" };
    }

    [Fact]
    public void SerializesCastValuesAndAppliesVisibilityRules()
    {
        var user = new SerializedUser();
        user.ForceFill(new Dictionary<string, object?> { ["name"] = "Taylor", ["password"] = "secret", ["active"] = 1 });
        Assert.False(user.ToDictionary().ContainsKey("password"));
        using (var json = System.Text.Json.JsonDocument.Parse(user.ToJson()))
            Assert.True(json.RootElement.GetProperty("active").GetBoolean());
        user.SetVisible(["name"]);
        Assert.Equal(new[] { "name" }, user.ToDictionary().Keys);
        user.MakeVisible("password");
        Assert.Equal("secret", user.ToDictionary()["password"]);
        user.MakeHidden("name");
        Assert.False(user.ToDictionary().ContainsKey("name"));
        Assert.Equal("Taylor", user["name"]);
        user.SetVisible([]).SetHidden([]);
        Assert.Equal(3, user.ToDictionary().Count);
    }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        protected override IReadOnlyCollection<string> Fillable => ["title"];
    }

    [Fact]
    public void QueriesAndCreatesRelatedModelsWithParentKeys()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new LaravelDotnet.Database.SqliteSchemaBuilder(db);
        schema.Create("users", table => { table.Id(); table.String("name"); });
        schema.Create("posts", table => { table.Id(); table.Integer("user_id").Nullable(); table.String("title"); });
        var user = new User();
        user["name"] = "Taylor";
        user.Save(db);
        var post = user.HasMany<Post>(db).Create(new Dictionary<string, object?> { ["title"] = "First", ["user_id"] = 99 });
        Assert.Equal(user.GetKey(), post["user_id"]);
        Assert.Equal("First", Assert.Single(user.HasMany<Post>(db).Get())["title"]);
        Assert.Equal(user.GetKey(), post.BelongsTo<User>(db).First()!.GetKey());
        Assert.Empty(new User().HasMany<Post>(db).Get());
        Assert.Null(new Post().BelongsTo<User>(db).First());
    }
    private sealed class QueryUser : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
        protected override IReadOnlyCollection<string> Fillable => ["name"];
    }

    [Fact]
    public void QueriesHydratedModelsAndCreatesThroughMassAssignment()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        new LaravelDotnet.Database.SqliteSchemaBuilder(db).Create("users", table => { table.Id(); table.String("name"); });
        Model.Query<QueryUser>(db).Create(new Dictionary<string, object?> { ["name"] = "B" });
        Model.Query<QueryUser>(db).Create(new Dictionary<string, object?> { ["name"] = "A" });
        var dispatcher = new LaravelDotnet.Events.EventDispatcher();
        var retrieved = 0;
        dispatcher.Listen("eloquent.retrieved: " + typeof(QueryUser).FullName,
            (Action<LaravelDotnet.Events.EventContext>)(_ => retrieved++));
        var query = Model.Query<QueryUser>(db);
        query.EventDispatcher = dispatcher;
        var models = query.OrderBy("name").Get();
        Assert.Equal(new object?[] { "A", "B" }, models.Select(model => model["name"]));
        Assert.All(models, model => { Assert.True(model.Exists); Assert.True(model.IsClean()); });
        Assert.Equal(2, retrieved);
        Assert.Equal(1L, Model.Query<QueryUser>(db).Where("name", "A").Count());
        Assert.Equal("B", Model.Query<QueryUser>(db).Find(1)!["name"]);
        Assert.Null(Model.Query<QueryUser>(db).Find(99));
    }

    [Fact]
    public void DispatchesLifecycleEventsAndHonorsCancellation()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        new LaravelDotnet.Database.SqliteSchemaBuilder(db).Create("users", table => { table.Id(); table.String("name"); });
        var dispatcher = new LaravelDotnet.Events.EventDispatcher();
        var observed = new List<string>();
        dispatcher.Listen("eloquent.*", (Action<LaravelDotnet.Events.EventContext>)(message => observed.Add(message.Name.Split(':')[0])));
        var user = new User { EventDispatcher = dispatcher };
        user["name"] = "Taylor";
        user.Save(db);
        user["name"] = "Updated";
        user.Save(db);
        user.Delete(db);
        Assert.Equal(new[] { "eloquent.saving", "eloquent.creating", "eloquent.created", "eloquent.saved",
            "eloquent.saving", "eloquent.updating", "eloquent.updated", "eloquent.saved",
            "eloquent.deleting", "eloquent.deleted" }, observed);
        dispatcher.Listen("eloquent.creating: " + typeof(User).FullName, (Func<LaravelDotnet.Events.EventContext, object?>)(_ => false));
        var cancelled = new User { EventDispatcher = dispatcher };
        cancelled["name"] = "Cancelled";
        Assert.False(cancelled.Save(db));
        Assert.False(cancelled.Exists);
        Assert.Equal(0L, new LaravelDotnet.Database.SqliteQueryBuilder("users").Count(db));
    }
    private sealed class TimestampedUser : Model
    {
        public override string Table => "users";
        protected override DateTimeOffset FreshTimestamp() => new(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);
    }

    [Fact]
    public void WritesTimestampsAndPreservesExplicitValues()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        new LaravelDotnet.Database.SqliteSchemaBuilder(db).Create("users", table =>
        {
            table.Id();
            table.String("name");
            table.Timestamps();
        });
        var user = new TimestampedUser();
        user["name"] = "Taylor";
        user["created_at"] = "2019-01-01 00:00:00";
        user.Save(db);
        Assert.Equal("2019-01-01 00:00:00", user["created_at"]);
        Assert.Equal("2020-01-02 03:04:05", user["updated_at"]);
        user["name"] = "Changed";
        user["updated_at"] = "2021-01-01 00:00:00";
        user.Save(db);
        Assert.Equal("2021-01-01 00:00:00", user["updated_at"]);
        user.Save(db);
        Assert.Equal("2021-01-01 00:00:00", user["updated_at"]);
        user["name"] = "Changed again";
        user.Save(db);
        Assert.Equal("2020-01-02 03:04:05", user["updated_at"]);
        Assert.Equal("2019-01-01 00:00:00", user["created_at"]);
    }

    [Fact]
    public void PersistsHydratesUpdatesAndDeletesModels()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        new LaravelDotnet.Database.SqliteSchemaBuilder(db).Create("users", table =>
        {
            table.Id();
            table.String("name");
        });
        var user = new User();
        user["name"] = "Taylor";
        Assert.True(user.Save(db));
        Assert.True(user.Exists);
        Assert.True(user.WasRecentlyCreated);
        Assert.Equal(1L, user.GetKey());
        Assert.True(user.IsClean());
        var loaded = Assert.IsType<User>(Model.Find<User>(db, 1));
        Assert.False(loaded.WasRecentlyCreated);
        loaded["name"] = "Updated";
        loaded["id"] = 2L;
        loaded.Save(db);
        Assert.True(loaded.WasChanged("name"));
        Assert.Null(Model.Find<User>(db, 1));
        Assert.Equal("Updated", Model.Find<User>(db, 2)!["name"]);
        Assert.True(loaded.Delete(db));
        Assert.False(loaded.Exists);
        Assert.Null(Model.Find<User>(db, 2));
    }
    private sealed class JsonUser : Model
    {
        protected override IReadOnlyCollection<string> Fillable => ["options->enabled"];
        protected override IReadOnlyDictionary<string, string> Casts =>
            new Dictionary<string, string> { ["options"] = "array" };
    }

    [Fact]
    public void CastsJsonAndUpdatesFillableObjectPaths()
    {
        var user = new JsonUser();
        user.SetRawAttributes(new Dictionary<string, object?> { ["options"] = "{\"enabled\":false,\"theme\":\"dark\"}" }, sync: true);
        user.Fill(new Dictionary<string, object?> { ["options->enabled"] = true, ["options->admin"] = true });
        var options = Assert.IsType<System.Text.Json.Nodes.JsonObject>(user["options"]);
        Assert.True(options["enabled"]!.GetValue<bool>());
        Assert.Equal("dark", options["theme"]!.GetValue<string>());
        Assert.Null(options["admin"]);
        Assert.True(user.IsDirty("options"));
        user.SyncOriginal();
        user["options"] = new Dictionary<string, object?> { ["enabled"] = true, ["theme"] = "dark" };
        Assert.True(user.IsClean("options"));
        Assert.IsType<string>(user.GetAttributes()["options"]);
        user.SetAttribute("options->nested->value", 42);
        Assert.Equal(42, ((System.Text.Json.Nodes.JsonObject)user["options"]!)["nested"]!["value"]!.GetValue<int>());
    }
    private sealed class CastUser : Model
    {
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string>
        {
            ["count"] = "integer", ["active"] = "boolean", ["ratio"] = "float",
            ["name"] = "string", ["amount"] = "decimal:2"
        };
    }

    [Fact]
    public void CastsPrimitiveAttributesAndComparesOriginalValues()
    {
        var user = new CastUser();
        user.SetRawAttributes(new Dictionary<string, object?>
        {
            ["count"] = "12", ["active"] = "0", ["ratio"] = "1.5", ["name"] = true, ["amount"] = "1.235"
        }, sync: true);
        Assert.Equal(12L, user["count"]);
        Assert.Equal(false, user["active"]);
        Assert.Equal(1.5, user["ratio"]);
        Assert.Equal("1", user["name"]);
        Assert.Equal("1.24", user["amount"]);
        user["count"] = 12;
        user["active"] = false;
        Assert.True(user.IsClean());
        Assert.Equal(12L, user.GetOriginal("count"));
        user["count"] = null;
        Assert.True(user.IsDirty("count"));
        Assert.Null(user["count"]);
    }
    private sealed class FillableUser : Model
    {
        protected override IReadOnlyCollection<string> Fillable => ["name", "options->enabled"];
    }
    private sealed class GuardedUser : Model
    {
        protected override IReadOnlyCollection<string> Guarded => ["admin"];
    }
    private sealed class OpenUser : Model
    {
        protected override IReadOnlyCollection<string> Guarded => [];
    }

    [Fact]
    public void AppliesFillableAndGuardedMassAssignmentRules()
    {
        var values = new Dictionary<string, object?> { ["name"] = "Taylor", ["admin"] = true };
        Assert.Throws<MassAssignmentException>(() => new User().Fill(values));
        var fillable = new FillableUser();
        fillable.Fill(values);
        Assert.Equal("Taylor", fillable["name"]);
        Assert.Null(fillable["admin"]);
        Assert.True(fillable.IsFillable("options->enabled"));
        var guarded = new GuardedUser();
        guarded.Fill(values);
        Assert.Null(guarded["admin"]);
        Assert.False(guarded.IsFillable("ADMIN"));
        var open = new OpenUser();
        Assert.True(open.IsFillable("admin"));
        Assert.False(open.IsFillable("_internal"));
        Assert.False(open.IsFillable("nested.value"));
        open.ForceFill(values);
        Assert.Equal(true, open["admin"]);
    }

    [Fact]
    public void TracksDirtyAttributesWithLaravelNumericEquivalence()
    {
        var model = new User();
        model.ForceFill(new Dictionary<string, object?> { ["foo"] = "1", ["bar"] = 2, ["baz"] = 3 }).SyncOriginal();
        model["foo"] = 1;
        model["bar"] = 20;
        model["baz"] = 30;
        Assert.True(model.IsDirty());
        Assert.False(model.IsDirty("foo"));
        Assert.True(model.IsDirty("bar", "baz"));
        Assert.Equal(new[] { "bar", "baz" }, model.GetDirty().Keys);
        model.SyncChanges().SyncOriginal();
        Assert.True(model.IsClean());
        Assert.True(model.WasChanged("bar"));
        Assert.Equal(20, model.GetOriginal("bar"));
    }

    [Fact]
    public void DistinguishesNullZeroAndMissingAttributes()
    {
        var model = new User();
        model.SetRawAttributes(new Dictionary<string, object?> { ["number"] = null }, sync: true);
        Assert.True(model.IsClean());
        model["number"] = 0;
        Assert.True(model.IsDirty("number"));
        model["new"] = null;
        Assert.True(model.IsDirty("new"));
        model.SyncOriginalAttribute("number");
        Assert.False(model.IsDirty("number"));
        Assert.Equal("fallback", model.GetOriginal("missing", "fallback"));
    }
}
