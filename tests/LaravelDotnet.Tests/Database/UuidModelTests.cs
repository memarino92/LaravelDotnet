using System.Net;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using LaravelDotnet.Routing;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// EloquentUniqueStringPrimaryKeysTest UUID create/quiet/custom-key/upsert contracts;
// DatabaseEloquentModelTest UUID replication and primary key type preservation.
public sealed class UuidModelTests
{
    public class User : UuidModel
    {
        public override string Table => "users";
        public override bool Timestamps => false;
        public override IReadOnlyCollection<string> UniqueIds => [KeyName, "foo", "bar"];
        protected override IReadOnlyCollection<string> Guarded => [];
    }
    private sealed class SlugUser : User { public override string RouteKeyName => "slug"; }
    private sealed class SecondaryUser : UuidModel
    {
        public override string Table => "secondary_users";
        public override bool Timestamps => false;
        public override IReadOnlyCollection<string> UniqueIds => ["foo", "bar"];
    }
    private sealed class Picture : UuidModel
    {
        public override bool Timestamps => false;
        public override string KeyName => "uuid";
    }
    private sealed class PlainUser : Model
    {
        public override string Table => "secondary_users";
        public override bool Timestamps => false;
    }
    private sealed class StringKeyUser : Model
    {
        public override string Table => "secondary_users";
        public override bool Timestamps => false;
        public override string KeyType => "string";
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CreatesUuidV7PrimaryAndAdditionalKeysNormallyAndQuietly(bool quiet)
    {
        using var db = OpenDatabase();
        var user = new User();
        var events = new EventDispatcher();
        var created = 0;
        events.Listen("eloquent.creating: " + typeof(User).FullName, _ =>
        {
            Assert.True(Str.IsUuid(user.GetKey(), 7));
            Assert.True(Str.IsUuid(user["foo"], 7));
        });
        events.Listen("eloquent.created: " + typeof(User).FullName, _ => { created++; });
        user.EventDispatcher = events;
        Assert.True(quiet ? user.SaveQuietly(db) : user.Save(db));
        Assert.False(user.Incrementing);
        Assert.Equal("string", user.KeyType);
        Assert.True(user.WasRecentlyCreated);
        Assert.Equal(quiet ? 0 : 1, created);
        Assert.All(new[] { "id", "foo", "bar" }, key => Assert.True(Str.IsUuid(user[key], 7)));
        Assert.Equal(3, new[] { user["id"], user["foo"], user["bar"] }.Distinct().Count());
        Assert.Equal(user.GetKey(), Model.Find<User>(db, user.GetKey()!)!.GetKey());
        Assert.Same(events, user.EventDispatcher);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UuidsOnSecondaryColumnsRetainIncrementingIntegerPrimaryKey(bool quiet)
    {
        using var db = OpenDatabase();
        var user = new SecondaryUser();
        Assert.True(quiet ? user.SaveQuietly(db) : user.Save(db));
        Assert.True(user.Incrementing);
        Assert.Equal("int", user.KeyType);
        Assert.Equal(1L, user.GetKey());
        Assert.True(Str.IsUuid(user["foo"], 7));
        Assert.True(Str.IsUuid(user["bar"], 7));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CustomPrimaryKeyColumnUsesDefaultGeneratedColumnMetadata(bool quiet)
    {
        using var db = OpenDatabase();
        var picture = new Picture();
        Assert.True(quiet ? picture.SaveQuietly(db) : picture.Save(db));
        Assert.Equal(new[] { "uuid" }, picture.UniqueIds);
        Assert.True(Str.IsUuid(picture.GetKey(), 7));
        Assert.False(picture.GetAttributes().ContainsKey("id"));
        Assert.Equal(picture.GetKey(), Model.Find<Picture>(db, picture.GetKey()!)!.GetKey());
    }

    [Fact]
    public void ExplicitValidKeysAreRetainedAndReplicationRegeneratesEveryIdentifier()
    {
        using var db = OpenDatabase();
        const string supplied = "ccf55569-bc4a-4450-875f-b5cffb1b34ec";
        var user = Model.Query<User>(db).Create(new Dictionary<string, object?> { ["id"] = supplied, ["slug"] = "first" });
        Assert.Equal(supplied, user.GetKey());
        user.SetRelation("cached", new object());
        var copy = Assert.IsType<User>(user.Replicate());
        Assert.False(copy.Exists);
        Assert.All(new[] { "id", "foo", "bar" }, key => Assert.Null(copy[key]));
        Assert.Equal("first", copy["slug"]);
        Assert.Same(user.GetRelation("cached"), copy.GetRelation("cached"));
        copy["slug"] = "copy";
        Assert.True(copy.Save(db));
        Assert.All(new[] { "id", "foo", "bar" }, key =>
        {
            Assert.True(Str.IsUuid(copy[key], 7));
            Assert.NotEqual(user[key], copy[key]);
        });
    }

    [Fact]
    public void UuidUpsertGeneratesKeysForNewRowsAndPreservesExistingKeys()
    {
        using var db = OpenDatabase();
        var original = Model.Query<User>(db).Create(new Dictionary<string, object?> { ["slug"] = "one" });
        Model.Query<User>(db).Create(new Dictionary<string, object?> { ["slug"] = "two" });
        Assert.Equal(2, Model.Query<User>(db).Upsert(new[]
        {
            new Dictionary<string, object?> { ["slug"] = "three", ["name"] = "New" },
            new Dictionary<string, object?> { ["slug"] = "two", ["name"] = "Changed" }
        }, "slug"));
        Assert.Equal(3, Model.Query<User>(db).Count());
        Assert.Equal(original.GetKey(), Model.Query<User>(db).Where("slug", "one").First()!.GetKey());
        Assert.All(Model.Query<User>(db).Get(), user => Assert.True(Str.IsUuid(user.GetKey(), 7)));
    }

    [Theory]
    [InlineData("bad")]
    [InlineData("1")]
    [InlineData("")]
    public async Task InvalidGeneratedKeysAreRejectedBeforeDatabaseLookup(string key)
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var model = new User();
        var error = Assert.Throws<ModelNotFoundException>(() => model.ResolveRouteBindingQuery(Model.Query<User>(db), key));
        Assert.Equal(typeof(User), error.ModelType);
        Assert.Equal(new object?[] { key }, error.Ids);
        var resolver = new EloquentRouteModelResolver<User>(db);
        Assert.Null(await resolver.ResolveAsync(key, null, CancellationToken.None));
        Assert.Null(await resolver.ResolveAsync(key, "foo", CancellationToken.None));
        Assert.Equal(0, db.ReaderCount);
    }

    [Fact]
    public async Task RouteBindingValidatesOnlyGeneratedColumnsAndRespectsCustomDefaultField()
    {
        using var db = OpenDatabase();
        var user = Model.Query<User>(db).Create(new Dictionary<string, object?> { ["slug"] = "first" });
        var resolver = new EloquentRouteModelResolver<User>(db);
        Assert.Equal(user.GetKey(), (await resolver.ResolveAsync((string)user.GetKey()!, null, CancellationToken.None))!.GetKey());
        Assert.Equal(user.GetKey(), (await resolver.ResolveAsync((string)user["foo"]!, "foo", CancellationToken.None))!.GetKey());
        Assert.Equal(user.GetKey(), (await resolver.ResolveAsync("first", "slug", CancellationToken.None))!.GetKey());
        var custom = new EloquentRouteModelResolver<SlugUser>(db);
        Assert.Equal(user.GetKey(), (await custom.ResolveAsync("first", null, CancellationToken.None))!.GetKey());
        Assert.Null(await custom.ResolveAsync("bad", "id", CancellationToken.None));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => resolver.ResolveAsync("bad", null, cancelled.Token));
    }

    [Fact]
    public async Task HttpBindingReturnsMissingResponseForMalformedUuidAndResolvesValidUuid()
    {
        using var db = OpenDatabase();
        var user = Model.Query<User>(db).Create(new Dictionary<string, object?> { ["slug"] = "first" });
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IRouteModelResolver<User>>(new EloquentRouteModelResolver<User>(db));
        await using var app = builder.Build();
        app.MapLaravelGet("/users/{user}", (RouteModel<User> user) => (string)user.Value.GetKey()!);
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.GetAsync("/users/not-a-uuid");
        Assert.Equal(HttpStatusCode.NotFound, invalid.StatusCode);
        Assert.Equal(user.GetKey(), await client.GetStringAsync("/users/" + user.GetKey()));
    }

    [Fact]
    public void IncrementingKeysUseDeclaredKeyTypeAndExplicitRuntimeCastsTakePrecedence()
    {
        using var db = OpenDatabase();
        var saved = new StringKeyUser();
        Assert.True(saved.Save(db));
        Assert.Equal("1", saved.GetKey());
        Assert.Equal("1", Model.Find<StringKeyUser>(db, "1")!.GetKey());
        var integer = Model.Hydrate<PlainUser>(new Dictionary<string, object?> { ["id"] = "007" });
        Assert.Equal(7L, integer.GetKey());
        var text = Model.Hydrate<StringKeyUser>(new Dictionary<string, object?> { ["id"] = 7L });
        Assert.Equal("7", text.GetKey());
        text.MergeCasts(new Dictionary<string, string> { ["id"] = "integer" });
        Assert.Equal(7L, text.GetKey());
    }

    [Fact]
    public void QuietSaveRestoresDispatcherAfterFailureAndUsesCallerTransaction()
    {
        using var db = OpenDatabase();
        var user = new User();
        var events = new EventDispatcher();
        var calls = 0;
        events.Listen("eloquent.saving: " + typeof(User).FullName, _ => { calls++; });
        user.EventDispatcher = events;
        user["missing_column"] = 1;
        Assert.Throws<SqliteException>(() => user.SaveQuietly(db));
        user.SetRawAttributes(new Dictionary<string, object?> { ["slug"] = "transactional" });
        Assert.True(user.Save(db));
        Assert.Equal(1, calls);
        var other = new User { EventDispatcher = events };
        using (var transaction = db.BeginTransaction())
        {
            Assert.True(other.SaveQuietly(db, transaction));
            transaction.Rollback();
        }
        Assert.Equal(1, Model.Query<User>(db).Count());
        Assert.Same(events, user.EventDispatcher);
        user["name"] = "Changed";
        Assert.True(user.Save(db));
        Assert.Equal(2, calls);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id TEXT PRIMARY KEY NOT NULL, foo TEXT NOT NULL, bar TEXT NOT NULL, slug TEXT UNIQUE, name TEXT);
            CREATE TABLE secondary_users (id INTEGER PRIMARY KEY, foo TEXT, bar TEXT);
            CREATE TABLE pictures (uuid TEXT PRIMARY KEY NOT NULL);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
