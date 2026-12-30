using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// HasMany::one/MorphMany::one and
// DatabaseEloquentHasOneOrManyWithAttributesPendingTest::testOneKeepsAttributesFrom*.
public sealed class SingularRelationshipConversionTests
{
    private sealed class Parent : Model
    {
        public override string Table => "parents";
        public override bool Timestamps => false;
        public override string MorphClass => "parent";
    }
    private sealed class Item : Model
    {
        public override string Table => "items";
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Guarded => [];
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnePreservesPendingDefaultsParentKeysMorphMetadataAndInverseReference(bool morph)
    {
        using var db = new SqliteConnection();
        var parent = NewParent();
        HasOneOrManyRelation<Item> one = morph
            ? parent.MorphMany<Item>(db, "subject").Inverse("parent").WithAttributes("name", "pending", false).One()
            : parent.HasMany<Item>(db, "parent_id").Inverse("parent").WithAttributes("name", "pending", false).One();
        Assert.IsType(morph ? typeof(MorphOneRelation<Item>) : typeof(HasOneRelation<Item>), one);
        var model = one.Make();
        Assert.Equal("pending", model["name"]);
        Assert.Equal(1L, model[morph ? "subject_id" : "parent_id"]);
        if (morph) Assert.Equal("parent", model["subject_type"]);
        Assert.Same(parent, model.GetRelation("parent"));
        Assert.False(model.Exists);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConversionReusesConstraintsWithoutDuplicatingThemAndReturnsTheFirstRelatedRow(bool morph)
    {
        using var db = OpenDatabase();
        var parent = NewParent();
        HasOneOrManyRelation<Item> many = morph ? parent.MorphMany<Item>(db, "subject") : parent.HasMany<Item>(db, "parent_id");
        many.Where("votes", ">", 0).OrderBy("id", "desc");
        var sql = many.QueryBuilder.ToSql();
        var one = many.One();
        Assert.Same(many.QueryBuilder, one.QueryBuilder);
        Assert.Equal(sql, one.QueryBuilder.ToSql());
        var model = Assert.IsType<Item>(one.GetResults());
        Assert.Equal(2L, model.GetKey());
        Assert.Contains("limit 1", many.QueryBuilder.ToSql(), StringComparison.Ordinal);
    }

    [Fact]
    public void ConvertedQuerySharesPendingCastsSoftDeleteOptionsAndEventDispatcher()
    {
        using var db = OpenDatabase();
        var many = NewParent().HasMany<Item>(db, "parent_id");
        var one = many.One();
        one.WithAttributes("name", "from one", false).WithCasts(new Dictionary<string, string> { ["votes"] = "boolean" });
        Assert.Equal("from one", many.Make()["name"]);
        Assert.Equal(true, many.Make(Data(("votes", 2)))["votes"]);
        one.WithTrashed();
        Assert.Equal(3, many.Count());
        var events = new EventDispatcher();
        var retrieved = 0;
        events.Listen("eloquent.retrieved: " + typeof(Item).FullName, _ => { retrieved++; });
        one.EventDispatcher = events;
        Assert.Same(events, many.EventDispatcher);
        many.First();
        Assert.Equal(1, retrieved);
    }

    [Fact]
    public void EagerLoadingConfigurationIsRetainedAcrossConversionAndIndependentClone()
    {
        using var db = OpenDatabase();
        var many = NewParent().HasMany<Item>(db, "parent_id");
        many.WithBelongsTo<Parent>("loadedParent", "parent_id");
        var one = many.One();
        var model = one.GetResults()!;
        Assert.Equal(1L, Assert.IsType<Parent>(model.GetRelation("loadedParent")).GetKey());
        var copy = one.Clone();
        var cloned = copy.GetResults()!;
        Assert.Equal(1L, Assert.IsType<Parent>(cloned.GetRelation("loadedParent")).GetKey());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConvertedRelationSupportsDefaultsWithTheCorrectPreparation(bool morph)
    {
        using var db = OpenDatabase();
        var parent = NewParent(); parent["id"] = 99;
        Item? result;
        if (morph) result = parent.MorphMany<Item>(db, "subject").WithAttributes("votes", 7, false).One()
            .WithDefault(Data(("name", "default"))).GetResults();
        else result = parent.HasMany<Item>(db, "parent_id").WithAttributes("votes", 7, false).One()
            .WithDefault(Data(("name", "default"))).GetResults();
        Assert.NotNull(result);
        Assert.False(result.Exists);
        Assert.Equal("default", result["name"]);
        Assert.Equal(7, result["votes"]);
        Assert.Equal(99L, result[morph ? "subject_id" : "parent_id"]);
    }

    [Fact]
    public void CloningConvertedRelationDetachesFiltersDefaultsAndScopeFlags()
    {
        using var db = OpenDatabase();
        var many = NewParent().HasMany<Item>(db, "parent_id").WithAttributes("name", "source", false);
        var one = many.One();
        var copy = one.Clone();
        copy.WithTrashed().Where("id", 3).WithAttributes("name", "copy", false);
        Assert.Equal(1, copy.Count());
        Assert.Equal(2, many.Count());
        Assert.Equal("source", many.Make()["name"]);
        Assert.Equal("copy", copy.Make()["name"]);
        Assert.NotSame(one.QueryBuilder, copy.QueryBuilder);
        one.Where("id", 1);
        Assert.Equal(1, many.Count());
    }

    [Fact]
    public void ConversionDoesNotInvokeCloneCallbacksAndExplicitCloneRetainsThem()
    {
        using var db = new SqliteConnection();
        var many = NewParent().HasMany<Item>(db, "parent_id");
        var clones = new List<ModelQuery<Item>>();
        many.OnClone(clone => clones.Add(clone));
        var one = many.One();
        Assert.Empty(clones);
        var copy = one.Clone();
        Assert.Same(copy, Assert.Single(clones));
        Assert.IsType<HasOneRelation<Item>>(copy);
    }

    [Fact]
    public void ConvertedSaveAndReadRetainTheCallerTransaction()
    {
        using var db = OpenDatabase();
        using (var transaction = db.BeginTransaction())
        {
            var many = NewParent().HasMany<Item>(db, "parent_id", transaction: transaction);
            var one = many.One();
            var created = one.Create(Data(("name", "transactional"), ("votes", 4)));
            Assert.True(created.Exists);
            Assert.Equal(1L, created["parent_id"]);
            Assert.Equal(3, many.Count());
            transaction.Rollback();
        }
        Assert.Equal(2, NewParent().HasMany<Item>(db, "parent_id").Count());
    }

    [Fact]
    public void SharedDeleteOverrideReceivesTheRelationPerformingTheWrite()
    {
        using var db = OpenDatabase();
        var many = NewParent().HasMany<Item>(db, "parent_id");
        ModelQuery<Item>? observed = null;
        many.OnDelete(query => { observed = query; return 42; });
        var one = many.One();
        Assert.Equal(42, one.Delete());
        Assert.Same(one, observed);
        Assert.Equal(2, many.Count());
    }

    private static Parent NewParent()
    {
        var parent = new Parent(); parent["id"] = 1;
        return parent;
    }
    private static Dictionary<string, object?> Data(params (string Key, object? Value)[] values) => values.ToDictionary(pair => pair.Key, pair => pair.Value);
    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE parents (id INTEGER PRIMARY KEY);
            INSERT INTO parents VALUES (1);
            CREATE TABLE items (id INTEGER PRIMARY KEY, parent_id INTEGER, subject_id INTEGER, subject_type TEXT,
                name TEXT, votes INTEGER, deleted_at TEXT);
            INSERT INTO items VALUES (1,1,1,'parent','first',1,NULL),(2,1,1,'parent','second',2,NULL),
                (3,1,1,'parent','trashed',3,'2020-01-01'),(4,2,1,'other','different',4,NULL);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
