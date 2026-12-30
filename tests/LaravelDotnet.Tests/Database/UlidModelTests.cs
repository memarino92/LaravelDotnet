using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using LaravelDotnet.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// EloquentUniqueStringPrimaryKeysTest ULID create/quiet cases and
// DatabaseEloquentModelTest ULID replication cases.
public sealed class UlidModelTests
{
    private sealed class Post : UlidModel
    {
        public override bool Timestamps => false;
        public override IReadOnlyCollection<string> UniqueIds => [KeyName, "foo", "bar"];
        protected override IReadOnlyCollection<string> Guarded => [];
    }
    private sealed class Picture : UlidModel
    {
        public override bool Timestamps => false;
        public override string KeyName => "ulid";
    }
    private sealed class Secondary : UlidModel
    {
        public override string Table => "secondary_models";
        public override bool Timestamps => false;
        public override IReadOnlyCollection<string> UniqueIds => ["token"];
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavesLowercasePrimaryAndSecondaryUlidsNormallyAndQuietly(bool quiet)
    {
        using var db = OpenDatabase();
        var post = new Post();
        var events = new EventDispatcher();
        var calls = 0;
        events.Listen("eloquent.creating: " + typeof(Post).FullName, _ => { calls++; });
        post.EventDispatcher = events;
        Assert.True(quiet ? post.SaveQuietly(db) : post.Save(db));
        Assert.Equal(quiet ? 0 : 1, calls);
        Assert.False(post.Incrementing);
        Assert.Equal("string", post.KeyType);
        Assert.All(new[] { "id", "foo", "bar" }, key => AssertLowerUlid(post[key]));
        Assert.Equal(3, new[] { post["id"], post["foo"], post["bar"] }.Distinct().Count());
        Assert.Equal(post.GetKey(), Model.Find<Post>(db, post.GetKey()!)!.GetKey());
    }

    [Fact]
    public void CustomPrimaryKeyAndIntegerPrimaryWithSecondaryUlidUseCorrectMetadata()
    {
        using var db = OpenDatabase();
        var picture = new Picture();
        Assert.True(picture.Save(db));
        Assert.Equal(new[] { "ulid" }, picture.UniqueIds);
        AssertLowerUlid(picture.GetKey());
        Assert.Equal(picture.GetKey(), Model.Find<Picture>(db, picture.GetKey()!)!.GetKey());
        var secondary = new Secondary();
        Assert.True(secondary.SaveQuietly(db));
        Assert.True(secondary.Incrementing);
        Assert.Equal("int", secondary.KeyType);
        Assert.Equal(1L, secondary.GetKey());
        AssertLowerUlid(secondary["token"]);
    }

    [Fact]
    public void ReplicationRegeneratesAllUlidsAndUpsertKeepsExistingGeneratedKeys()
    {
        using var db = OpenDatabase();
        var original = Model.Query<Post>(db).Create(new Dictionary<string, object?> { ["slug"] = "one" });
        var copy = Assert.IsType<Post>(original.Replicate());
        Assert.All(new[] { "id", "foo", "bar" }, key => Assert.Null(copy[key]));
        copy["slug"] = "copy";
        Assert.True(copy.Save(db));
        Assert.All(new[] { "id", "foo", "bar" }, key => Assert.NotEqual(original[key], copy[key]));
        Assert.Equal(2, Model.Query<Post>(db).Upsert(new[]
        {
            new Dictionary<string, object?> { ["slug"] = "one", ["name"] = "Changed" },
            new Dictionary<string, object?> { ["slug"] = "new", ["name"] = "New" }
        }, "slug"));
        var updated = Model.Query<Post>(db).Where("slug", "one").First()!;
        Assert.Equal(original.GetKey(), updated.GetKey());
        Assert.Equal(original["foo"], updated["foo"]);
        Assert.Equal("Changed", updated["name"]);
        Assert.All(Model.Query<Post>(db).Get(), post => AssertLowerUlid(post.GetKey()));
    }

    [Theory]
    [InlineData("not-a-ulid")]
    [InlineData("80000000000000000000000000")]
    [InlineData("0000000000000000000000000I")]
    public async Task GeneratedRouteColumnsRejectMalformedUlidsWithoutDatabaseReads(string key)
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var resolver = new EloquentRouteModelResolver<Post>(db);
        Assert.Null(await resolver.ResolveAsync(key, null, CancellationToken.None));
        Assert.Null(await resolver.ResolveAsync(key, "foo", CancellationToken.None));
        Assert.Equal(0, db.ReaderCount);
    }

    [Fact]
    public async Task RoutesResolveGeneratedKeysAndOrdinarySlugFields()
    {
        using var db = OpenDatabase();
        var post = Model.Query<Post>(db).Create(new Dictionary<string, object?> { ["slug"] = "first" });
        var resolver = new EloquentRouteModelResolver<Post>(db);
        Assert.Equal(post.GetKey(), (await resolver.ResolveAsync((string)post.GetKey()!, null, CancellationToken.None))!.GetKey());
        Assert.Equal(post.GetKey(), (await resolver.ResolveAsync((string)post["foo"]!, "foo", CancellationToken.None))!.GetKey());
        Assert.Equal(post.GetKey(), (await resolver.ResolveAsync("first", "slug", CancellationToken.None))!.GetKey());
    }

    private static void AssertLowerUlid(object? value)
    {
        var text = Assert.IsType<string>(value);
        Assert.True(Str.IsUlid(text));
        Assert.Equal(text.ToLowerInvariant(), text);
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE posts (id TEXT PRIMARY KEY NOT NULL, foo TEXT NOT NULL, bar TEXT NOT NULL, slug TEXT UNIQUE, name TEXT);
            CREATE TABLE pictures (ulid TEXT PRIMARY KEY NOT NULL);
            CREATE TABLE secondary_models (id INTEGER PRIMARY KEY, token TEXT NOT NULL);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
