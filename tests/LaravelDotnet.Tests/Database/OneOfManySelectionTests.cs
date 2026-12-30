using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentHasOneOfManyTest, DatabaseEloquentMorphOneOfManyTest and
// Integration/Database/EloquentHasOneOfManyTest selection/tie/eager contracts.
public sealed class OneOfManySelectionTests
{
    private sealed class User : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
        public override string MorphClass => "user";
    }
    private sealed class Login : Model
    {
        public override string Table => "logins";
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Guarded => [];
    }
    private sealed class CustomLogin : Model
    {
        public override string Table => "custom_logins";
        public override string KeyName => "sequence";
        public override bool Timestamps => false;
    }

    [Theory]
    [InlineData("latest", 4)]
    [InlineData("oldest", 1)]
    [InlineData("max-price", 4)]
    [InlineData("min-price", 1)]
    public void SelectsOneModelUsingKeyOrScalarAggregate(string mode, long expected)
    {
        using var db = OpenDatabase();
        var relation = Parent(1).HasOne<Login>(db, "user_id");
        var selected = mode switch
        {
            "latest" => relation.LatestOfMany(),
            "oldest" => relation.OldestOfMany(),
            "max-price" => relation.OfMany("price", "MAX"),
            "min-price" => relation.OfMany("price", "min"),
            _ => throw new InvalidOperationException()
        };
        Assert.True(selected.IsOneOfMany);
        var model = selected.GetResults()!;
        Assert.Equal(expected, model.GetKey());
        Assert.DoesNotContain(model.GetAttributes().Keys, name => name.EndsWith("_aggregate", StringComparison.Ordinal));
    }

    [Fact]
    public void ShortcutAndScalarMinimumUseLaravelsDifferentPrimaryKeyTieBreaks()
    {
        using var db = OpenDatabase();
        var user = Parent(1);
        Assert.Equal(1L, user.HasOne<Login>(db, "user_id").OfMany("price", "min").GetResults()!.GetKey());
        Assert.Equal(2L, user.HasOne<Login>(db, "user_id").OldestOfMany("price").GetResults()!.GetKey());
        Assert.Equal(4L, user.HasOne<Login>(db, "user_id").LatestOfMany(new[] { "price", "score" }).GetResults()!.GetKey());
    }

    [Fact]
    public void MultipleAggregateColumnsAreEvaluatedInOrderAndAppendMissingKey()
    {
        using var db = OpenDatabase();
        var relation = Parent(1).HasOne<Login>(db, "user_id").OfMany(new Dictionary<string, string>
        {
            ["price"] = "max", ["score"] = "min"
        });
        Assert.Equal(3L, relation.GetResults()!.GetKey());
        var explicitKey = Parent(1).HasOne<Login>(db, "user_id").OfMany(new Dictionary<string, string>
        {
            ["price"] = "min", ["id"] = "min"
        });
        Assert.Equal(1L, explicitKey.GetResults()!.GetKey());
    }

    [Fact]
    public void OuterConstraintsDoNotChangeTheAggregateWinner()
    {
        using var db = OpenDatabase();
        var relation = Parent(1).HasOne<Login>(db, "user_id").LatestOfMany();
        relation.Where("logins.id", 1);
        Assert.Null(relation.GetResults());
        var before = Parent(1).HasOne<Login>(db, "user_id");
        before.Where("logins.id", 1);
        before.LatestOfMany();
        Assert.Null(before.GetResults());
    }

    [Fact]
    public void CallbackConstrainsEachAggregateStageWithIndependentBindings()
    {
        using var db = OpenDatabase();
        var stages = 0;
        var relation = Parent(1).HasOne<Login>(db, "user_id").OfMany(new Dictionary<string, string>
        {
            ["price"] = "max", ["score"] = "max"
        }, candidate => { stages++; candidate.Where("published", "<=", "2020-01-02"); }, relation: "current_price");
        Assert.Equal(3, stages); // price, score, implicit primary key.
        Assert.Equal("current_price", relation.OneOfManyAlias);
        Assert.Equal(2L, relation.GetResults()!.GetKey());
    }

    [Fact]
    public void NullAggregatesDoNotSelectRowsOrFallBackToLowerPriorityCandidates()
    {
        using var db = OpenDatabase();
        var allNull = Parent(3).HasOne<Login>(db, "user_id").OfMany("price");
        Assert.Null(allNull.GetResults());
        new SqliteQueryBuilder("logins").WhereIn("id", new[] { 3, 4 }).Update(db,
            new Dictionary<string, object?> { ["score"] = null });
        var relation = Parent(1).HasOne<Login>(db, "user_id").OfMany(new Dictionary<string, string>
        {
            ["price"] = "max", ["score"] = "max"
        });
        Assert.Null(relation.GetResults());
    }

    [Fact]
    public void SoftDeleteScopeAppliesInsideCandidatesAndCanBeRemovedBeforeSelection()
    {
        using var db = OpenDatabase();
        Assert.Equal(4L, Parent(1).HasOne<Login>(db, "user_id").LatestOfMany().GetResults()!.GetKey());
        var relation = Parent(1).HasOne<Login>(db, "user_id");
        relation.WithTrashed();
        Assert.Equal(5L, relation.LatestOfMany().GetResults()!.GetKey());
        var outerOnly = Parent(1).HasOne<Login>(db, "user_id").LatestOfMany();
        outerOnly.WithTrashed();
        Assert.Equal(4L, outerOnly.GetResults()!.GetKey());
    }

    [Fact]
    public void MorphSelectionGroupsByBothTypeAndForeignKey()
    {
        using var db = OpenDatabase();
        var relation = Parent(1).MorphOne<Login>(db, "loggable").LatestOfMany();
        Assert.Equal(4L, relation.GetResults()!.GetKey());
        Assert.Equal(1L, Parent(1).MorphOne<Login>(db, "loggable").OldestOfMany().GetResults()!.GetKey());
    }

    [Fact]
    public void EagerLoadingHydratesOnlyWinnersAndRespectsExplicitProjection()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var events = new EventDispatcher();
        var retrieved = 0;
        events.Listen("eloquent.retrieved: " + typeof(Login).FullName, _ => { retrieved++; });
        var query = Model.Query<User>(db);
        query.EventDispatcher = events;
        var users = query.WithHasOne<Login>("latest", "user_id", configure: related =>
        {
            related.LatestOfMany();
            related.QueryBuilder.Select("id", "user_id");
        }).OrderBy("id").Get();
        Assert.Equal(2, db.ReaderCount);
        Assert.Equal(3, retrieved);
        Assert.Equal(4L, Assert.IsType<Login>(users[0].GetRelation("latest")).GetKey());
        Assert.Equal(7L, Assert.IsType<Login>(users[1].GetRelation("latest")).GetKey());
        Assert.Equal(8L, Assert.IsType<Login>(users[2].GetRelation("latest")).GetKey());
        Assert.All(users, user => Assert.Equal(new[] { "id", "user_id" }, Assert.IsType<Login>(user.GetRelation("latest")).GetAttributes().Keys.Order()));
    }

    [Fact]
    public void EagerMorphSelectionAndExistenceQueriesUseTheSameWinner()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WithMorphOne<Login>("latest", "loggable", configure: query => query.LatestOfMany())
            .OrderBy("id").Get();
        Assert.Equal(4L, Assert.IsType<Login>(users[0].GetRelation("latest")).GetKey());
        var matching = Model.Query<User>(db).WhereHasOne<Login>(query =>
        {
            query.LatestOfMany(); query.Where("logins.price", ">", 15);
        }, "user_id").Get();
        Assert.Equal(1L, Assert.Single(matching).GetKey());
        var morph = Model.Query<User>(db).WhereHasMorphOne<Login>("loggable", query =>
        {
            query.LatestOfMany(); query.Where("logins.price", ">", 15);
        }).Get();
        Assert.Equal(1L, Assert.Single(morph).GetKey());
    }

    [Fact]
    public void SelfReferencingExistenceQueriesKeepOuterAliasesSeparateFromCandidates()
    {
        using var db = OpenDatabase();
        var parents = Model.Query<Login>(db).WhereHasOne<Login>(query => query.LatestOfMany(), "user_id").OrderBy("logins.id").Get();
        Assert.Equal(new object?[] { 1L, 2L, 3L }, parents.Select(model => model.GetKey()));
    }

    [Fact]
    public void DefaultsClonesAndTransactionsRetainSelectionWithoutLeakingQueryChanges()
    {
        using var db = OpenDatabase();
        var relation = Parent(999).HasMany<Login>(db, "user_id").One().LatestOfMany()
            .WithDefault(new Dictionary<string, object?> { ["price"] = 42 });
        Assert.False(relation.GetResults()!.Exists);
        var selected = Parent(1).HasOne<Login>(db, "user_id").LatestOfMany();
        var clone = selected.Clone();
        clone.Where("logins.id", 1);
        Assert.Null(clone.GetResults());
        Assert.Equal(4L, selected.GetResults()!.GetKey());
        using var transaction = db.BeginTransaction();
        new SqliteQueryBuilder("logins").Where("id", 4).Delete(db, transaction: transaction);
        Assert.Equal(3L, Parent(1).HasOne<Login>(db, "user_id", transaction: transaction).LatestOfMany().GetResults()!.GetKey());
        transaction.Rollback();
    }

    [Fact]
    public void InvalidAggregateAndUnconfiguredRootQueryAreRejected()
    {
        using var db = OpenDatabase();
        var relation = Parent(1).HasOne<Login>(db, "user_id");
        Assert.Throws<ArgumentException>(() => relation.OfMany("price", "count"));
        Assert.False(relation.IsOneOfMany);
        Assert.Throws<InvalidOperationException>(() => Model.Query<Login>(db).LatestOfMany());
    }

    [Fact]
    public void CallbackCanJoinAdditionalTablesWhileSelectingCandidates()
    {
        using var db = OpenDatabase();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE states (login_id INTEGER, enabled INTEGER); INSERT INTO states VALUES (1,1),(2,0),(3,0)";
        command.ExecuteNonQuery();
        var selected = Parent(1).HasOne<Login>(db, "user_id").OfMany("price", "max", candidate =>
        {
            candidate.QueryBuilder.Join("states", "logins.id", "states.login_id").Where("states.enabled", 1);
        });
        Assert.Equal(1L, selected.GetResults()!.GetKey());
    }

    [Fact]
    public void NestedEagerLoadingAndLoadMissingKeepTheAggregateSelectionContext()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).OrderBy("id").Get();
        var loader = Model.Query<User>(db).WithHasOne<Login>("latest", "user_id", configure: related =>
        {
            related.LatestOfMany();
            related.WithBelongsTo<User>("owner", "user_id");
        });
        loader.LoadMissing(users);
        Assert.Equal(4L, Assert.IsType<Login>(users[0].GetRelation("latest")).GetKey());
        Assert.All(users, user =>
        {
            var login = Assert.IsType<Login>(user.GetRelation("latest"));
            Assert.Equal(user.GetKey(), Assert.IsType<User>(login.GetRelation("owner")).GetKey());
        });
        var copied = loader.Clone();
        var fresh = copied.OrderBy("id").Get();
        Assert.Equal(4L, Assert.IsType<Login>(fresh[0].GetRelation("latest")).GetKey());
    }

    [Fact]
    public void CustomPrimaryKeyProvidesTheDefaultSelectionAndImplicitTieBreak()
    {
        using var db = OpenDatabase();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE custom_logins (sequence INTEGER PRIMARY KEY, user_id INTEGER, price INTEGER); INSERT INTO custom_logins VALUES (10,1,5),(20,1,5)";
        command.ExecuteNonQuery();
        Assert.Equal(20L, Parent(1).HasOne<CustomLogin>(db, "user_id").LatestOfMany().GetResults()!.GetKey());
        Assert.Equal(10L, Parent(1).HasOne<CustomLogin>(db, "user_id").OfMany("price", "min").GetResults()!.GetKey());
        Assert.Equal(20L, Parent(1).HasOne<CustomLogin>(db, "user_id").OldestOfMany("price").GetResults()!.GetKey());
    }

    [Fact]
    public void CountAndExistsProjectionsAggregateOnlyTheSelectedWinner()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db)
            .WithCount<Login>("current", query => query.OfMany("price"), "user_id")
            .WithExists<Login>("current", query => query.OfMany("price"), "user_id")
            .OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 1L, 0L }, users.Select(user => user["current_count"]));
        Assert.Equal(new object?[] { true, true, false }, users.Select(user => user["current_exists"]));
        Assert.Empty(Model.Query<User>(db).WhereHasOne<Login>(query => query.LatestOfMany(), "user_id", count: 2).Get());
    }

    private static User Parent(long id)
    {
        var user = new User(); user["id"] = id;
        return user;
    }
    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY);
            INSERT INTO users VALUES (1),(2),(3);
            CREATE TABLE logins (id INTEGER PRIMARY KEY, user_id INTEGER, price INTEGER, score INTEGER,
                published TEXT, loggable_id INTEGER, loggable_type TEXT, deleted_at TEXT);
            INSERT INTO logins VALUES
                (1,1,10,1,'2020-01-01',1,'user',NULL),(2,1,10,2,'2020-01-02',1,'user',NULL),
                (3,1,20,3,'2020-01-03',1,'user',NULL),(4,1,20,4,'2020-01-04',1,'user',NULL),
                (5,1,30,5,'2020-01-05',1,'user','2020-01-06'),(6,2,5,1,'2020-01-01',2,'user',NULL),
                (7,2,5,2,'2020-01-02',2,'user',NULL),(8,3,NULL,NULL,'2020-01-01',3,'user',NULL),
                (9,99,100,9,'2020-01-09',1,'other',NULL);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
