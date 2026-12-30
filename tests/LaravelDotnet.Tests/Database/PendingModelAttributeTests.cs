using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentHasOneOrManyWithAttributesPendingTest and
// DatabaseEloquentBelongsToManyWithAttributesPendingTest.
public sealed class PendingModelAttributeTests
{
    private sealed class Parent : Model
    {
        public override string Table => "parents";
        public override bool Timestamps => false;
        public override string MorphClass => "parent";
    }
    private class Item : Model
    {
        public override string Table => "items";
        public override bool Timestamps => false;
        protected override IReadOnlyCollection<string> Guarded => [];
        protected override IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string> { ["visible"] = "boolean" };
    }
    private sealed class GuardedItem : Item
    {
        protected override IReadOnlyCollection<string> Guarded => ["*"];
        protected override IReadOnlyCollection<string> Fillable => ["name"];
    }
    private sealed class FullyGuardedItem : Model
    {
        public override string Table => "items";
        public override bool Timestamps => false;
    }

    [Theory]
    [InlineData("many")]
    [InlineData("one")]
    [InlineData("morph-many")]
    [InlineData("morph-one")]
    public void MakeAppliesPendingDefaultsCastsAndRelationshipKeysWithoutConditions(string kind)
    {
        using var db = new SqliteConnection(); // Make must not execute SQL.
        var parent = NewParent();
        HasOneOrManyRelation<Item> relation = kind switch
        {
            "many" => parent.HasMany<Item>(db, "parent_id"),
            "one" => parent.HasOne<Item>(db, "parent_id"),
            "morph-many" => parent.MorphMany<Item>(db, "subject"),
            "morph-one" => parent.MorphOne<Item>(db, "subject"),
            _ => throw new InvalidOperationException()
        };
        relation.Inverse("parent");
        var sql = relation.QueryBuilder.ToSql();
        var model = relation.WithAttributes(Data(("a key", "value"), ("visible", 1), ("parent_id", 999),
            ("subject_id", 999), ("subject_type", "wrong")), asConditions: false).Make();
        Assert.False(model.Exists);
        Assert.Equal("value", model["a key"]);
        Assert.Equal(true, model["visible"]);
        Assert.Equal(123L, model[kind.StartsWith("morph", StringComparison.Ordinal) ? "subject_id" : "parent_id"]);
        if (kind.StartsWith("morph", StringComparison.Ordinal)) Assert.Equal("parent", model["subject_type"]);
        Assert.Same(parent, model.GetRelation("parent"));
        Assert.Equal(sql, relation.QueryBuilder.ToSql());
    }

    [Fact]
    public void DefaultsAppendLastValueWinsAndExplicitAttributesIncludingNullTakePrecedence()
    {
        using var db = new SqliteConnection();
        var query = Model.Query<Item>(db).WithAttributes(Data(("name", "first"), ("secret", "default")), false)
            .WithAttributes("name", "second", false).WithAttributes("visible", 1, false);
        var model = query.Make(Data(("secret", null), ("extra", "explicit")));
        Assert.Equal("second", model["name"]);
        Assert.True(model.GetAttributes().ContainsKey("secret"));
        Assert.Null(model["secret"]);
        Assert.Equal("explicit", model["extra"]);
        Assert.Equal(true, model["visible"]);
    }

    [Fact]
    public void ConditionsFilterRelatedColumnsButPendingOnlyDefaultsDoNotChangeHydratedRows()
    {
        using var db = OpenDatabase();
        var parent = NewParent();
        var filtered = parent.HasMany<Item>(db, "parent_id").WithAttributes("visible", 1);
        Assert.Equal("visible", Assert.Single(filtered.Get())["name"]);
        Assert.Contains("\"items\".\"visible\"", filtered.QueryBuilder.ToSql(), StringComparison.Ordinal);
        var unfiltered = parent.HasMany<Item>(db, "parent_id").WithAttributes("visible", 1, asConditions: false);
        Assert.Equal(2, unfiltered.Count());
        Assert.Equal(false, unfiltered.OrderBy("id").First()!["visible"]);
        Assert.Equal(true, unfiltered.Make()["visible"]);
    }

    [Fact]
    public void MakeManyAndFindOrNewRetainPendingAttributesAndParentKeys()
    {
        using var db = OpenDatabase();
        var relation = NewParent().HasMany<Item>(db, "parent_id").WithAttributes("visible", 1, false);
        var models = relation.MakeMany([Data(("name", "one")), Data(("name", "two"), ("visible", null))]);
        Assert.All(models, model => { Assert.False(model.Exists); Assert.Equal(123L, model["parent_id"]); });
        Assert.Equal(true, models[0]["visible"]);
        Assert.Null(models[1]["visible"]);
        var missing = relation.FindOrNew(9999);
        Assert.False(missing.Exists);
        Assert.Equal(123L, missing["parent_id"]);
        Assert.Equal(true, missing["visible"]);
    }

    [Fact]
    public void QueryGuardRulesAndChildRelationshipDefaultsFollowTheirSeparateFillPaths()
    {
        using var db = OpenDatabase();
        var query = Model.Query<GuardedItem>(db).WithAttributes("secret", "pending", false);
        Assert.Null(query.Make(Data(("name", "normal")))["secret"]);
        Assert.Equal("pending", query.ForceCreate(Data(("name", "forced")))["secret"]);
        var relation = NewParent().HasMany<GuardedItem>(db, "parent_id").WithAttributes("secret", "relationship default", false);
        var child = relation.Create(Data(("name", "child"), ("secret", "guarded explicit")));
        Assert.Equal("relationship default", child["secret"]);
        var fullyGuarded = NewParent().HasMany<FullyGuardedItem>(db, "parent_id").WithAttributes("secret", "default", false).Make();
        Assert.Equal("default", fullyGuarded["secret"]);
        Assert.Equal(123L, fullyGuarded["parent_id"]);
    }

    [Fact]
    public void SavingExistingInstancesFillsOnlyMissingChildDefaultsAndPreservesNulls()
    {
        using var db = OpenDatabase();
        var relation = NewParent().HasMany<Item>(db, "parent_id").WithAttributes(Data(("visible", 1), ("secret", "default")), false);
        var model = new Item(); model["name"] = "saved"; model["secret"] = null;
        Assert.Same(model, relation.Save(model));
        Assert.Equal(true, model["visible"]);
        Assert.Null(model["secret"]);
        Assert.Equal(123L, model["parent_id"]);
    }

    [Fact]
    public void CreationVariantsAndFirstOrNewReceiveDefaultsWithoutReplacingExplicitInput()
    {
        using var db = OpenDatabase();
        var query = Model.Query<Item>(db).WithAttributes(Data(("visible", 1), ("secret", "default")), false);
        Assert.Equal(true, query.CreateQuietly(Data(("name", "quiet")))["visible"]);
        Assert.Equal("override", query.ForceCreateQuietly(Data(("name", "forced"), ("secret", "override")))["secret"]);
        var pending = query.FirstOrNew(Data(("name", "not present")));
        Assert.False(pending.Exists);
        Assert.Equal("default", pending["secret"]);
        var created = query.Clone().FirstOrCreate(Data(("name", "first or create")));
        Assert.Equal(true, created["visible"]);
    }

    [Fact]
    public void InputDictionariesAndClonedPendingStateAreIndependent()
    {
        using var db = new SqliteConnection();
        var attributes = Data(("name", "original"));
        var query = Model.Query<Item>(db).WithAttributes(attributes, false);
        attributes["name"] = "input mutated";
        var clone = query.Clone().WithAttributes("name", "clone", false);
        query.WithAttributes("secret", "source only", false);
        Assert.Equal("original", query.Make()["name"]);
        Assert.Equal("clone", clone.Make()["name"]);
        Assert.Null(clone.Make()["secret"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PivotCreationCombinesModelDefaultsWithPivotDefaultsAndMorphDiscriminator(bool morph)
    {
        using var db = OpenDatabase();
        var parent = NewParent();
        var relation = morph
            ? parent.MorphToMany<Item>(db, "subject", table: "subject_items", foreignPivotKey: "subject_id", relatedPivotKey: "item_id")
            : parent.BelongsToMany<Item>(db, "item_parent", "parent_id", "item_id");
        relation.WithAttributes("visible", 1, false).WithPivotValue("type", "meta");
        var model = relation.Create(Data(("name", "pending pivot")));
        Assert.Equal(true, model["visible"]);
        var row = Assert.Single(new SqliteQueryBuilder(morph ? "subject_items" : "item_parent").Get(db));
        Assert.Equal("meta", row["type"]);
        Assert.Equal(model.GetKey(), row["item_id"]);
        if (morph) Assert.Equal("parent", row["subject_type"]);
        Assert.Equal(model.GetKey(), relation.First()!.GetKey());
    }

    [Fact]
    public void ExplicitPivotValuesOverrideDefaultsAndFiltersStillUseConfiguredValue()
    {
        using var db = OpenDatabase();
        var relation = NewParent().BelongsToMany<Item>(db, "item_parent", "parent_id", "item_id").WithPivotValue("type", "meta");
        relation.Attach(1, Data(("type", "other")), touch: false);
        relation.AttachMany(new[] { 2, 3 }, touch: false);
        Assert.Equal(new object?[] { 2L, 3L }, relation.AllRelatedIds());
        Assert.Equal("other", new SqliteQueryBuilder("item_parent").Where("item_id", 1).First(db)!["type"]);
        Assert.Equal(2, relation.Detach(touch: false));
        Assert.Single(new SqliteQueryBuilder("item_parent").Get(db));
        Assert.Throws<ArgumentNullException>(() => relation.WithPivotValue("type", null));
    }

    [Fact]
    public void TransactionCopiesAndClonesRetainTheirOwnPivotDefaultState()
    {
        using var db = OpenDatabase();
        var relation = NewParent().BelongsToMany<Item>(db, "item_parent", "parent_id", "item_id").WithPivotValue("type", "meta");
        var clone = relation.Clone();
        relation.WithPivotValue("flag", "source");
        clone.AttachOrFail(1, touch: false);
        relation.AttachOrFail(2, touch: false);
        var rows = new SqliteQueryBuilder("item_parent").OrderBy("item_id").Get(db);
        Assert.Null(rows[0]["flag"]);
        Assert.Equal("source", rows[1]["flag"]);
        Assert.All(rows, row => Assert.Equal("meta", row["type"]));
    }

    private static Parent NewParent()
    {
        var parent = new Parent(); parent["id"] = 123;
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
            INSERT INTO parents VALUES (123);
            CREATE TABLE items (id INTEGER PRIMARY KEY, parent_id INTEGER, subject_id INTEGER, subject_type TEXT,
                name TEXT, visible INTEGER, secret TEXT);
            INSERT INTO items (id,parent_id,name,visible) VALUES (1,123,'existing',0),(2,123,'visible',1),(3,999,'other parent',1);
            CREATE TABLE item_parent (parent_id INTEGER, item_id INTEGER, type TEXT, flag TEXT);
            CREATE TABLE subject_items (subject_id INTEGER, subject_type TEXT, item_id INTEGER, type TEXT, flag TEXT);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
