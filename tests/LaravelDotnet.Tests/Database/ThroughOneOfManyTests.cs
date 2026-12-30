using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentHasOneThroughOfManyTest selection, scope, eager and existence scenarios.
public sealed class ThroughOneOfManyTests
{
    private sealed class Country : Model { public override bool Timestamps => false; }
    private sealed class User : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }

    [Theory]
    [InlineData("latest", 3)]
    [InlineData("oldest", 1)]
    [InlineData("max-price", 3)]
    [InlineData("min-price", 1)]
    public void SelectsAcrossAllIntermediatesForTheFarParent(string mode, long expected)
    {
        using var db = OpenDatabase();
        var relation = Parent(db).HasOneThrough<Post, User>(db);
        var selected = mode switch
        {
            "latest" => relation.LatestOfMany(),
            "oldest" => relation.OldestOfMany(),
            "max-price" => relation.OfMany("price", "max"),
            "min-price" => relation.OfMany("price", "min"),
            _ => throw new InvalidOperationException()
        };
        var post = selected.GetResults()!;
        Assert.Equal(expected, post.GetKey());
        Assert.Equal(1L, post["laravel_through_key"]);
        Assert.DoesNotContain(post.GetAttributes().Keys, key => key.EndsWith("_aggregate", StringComparison.Ordinal));
    }

    [Fact]
    public void CompositeAggregatesAndCallbacksRetainPriorityAndCandidateBindings()
    {
        using var db = OpenDatabase();
        var relation = Parent(db).HasManyThrough<Post, User>(db).One().OfMany(new Dictionary<string, string>
        {
            ["price"] = "max", ["score"] = "min"
        });
        Assert.Equal(2L, relation.GetResults()!.GetKey());
        var stages = 0;
        var constrained = Parent(db).HasOneThrough<Post, User>(db).OfMany("price", "max", candidate =>
        {
            stages++; candidate.Where("posts.published", "<=", "2020-01-02");
        });
        Assert.Equal(2, stages);
        Assert.Equal(2L, constrained.GetResults()!.GetKey());
    }

    [Theory]
    [InlineData(false, false, 3)]
    [InlineData(true, false, 4)]
    [InlineData(false, true, 5)]
    [InlineData(true, true, 5)]
    public void CandidateQueriesRespectBothSoftDeleteScopes(bool includeParents, bool includeRelated, long expected)
    {
        using var db = OpenDatabase();
        var relation = Parent(db).HasOneThrough<Post, User>(db).WithTrashedParents(includeParents);
        if (includeRelated) relation.WithTrashed();
        Assert.Equal(expected, relation.LatestOfMany().GetResults()!.GetKey());
    }

    [Fact]
    public void LaterOuterScopeAndFiltersDoNotChangeCapturedAggregateCandidates()
    {
        using var db = OpenDatabase();
        var relation = Parent(db).HasOneThrough<Post, User>(db).LatestOfMany();
        relation.WithTrashedParents().WithTrashed();
        Assert.Equal(3L, relation.GetResults()!.GetKey());
        var filtered = Parent(db).HasOneThrough<Post, User>(db).LatestOfMany();
        filtered.Where("posts.id", 1);
        Assert.Null(filtered.GetResults());
    }

    [Fact]
    public void CustomKeysSelectionsAndSameTableAliasesRemainValid()
    {
        using var db = OpenDatabase();
        var custom = Parent(db).HasOneThrough<Post, User>(db, "country_code", "author_code", "code", "code").LatestOfMany();
        custom.QueryBuilder.Select("id", "title");
        var post = custom.GetResults()!;
        Assert.Equal(3L, post.GetKey());
        Assert.Equal("us", post["laravel_through_key"]);
        Assert.Equal(new[] { "id", "laravel_through_key", "title" }, post.GetAttributes().Keys.Order());
        var self = Parent(db).HasOneThrough<User, User>(db, "country_id", "id", "id", "id").LatestOfMany();
        Assert.Equal(2L, self.GetResults()!.GetKey());
        Assert.Contains("laravel_through_r", self.QueryBuilder.ToSql(), StringComparison.Ordinal);
    }

    [Fact]
    public void EagerLoadingHydratesOneWinnerPerFarParentAndRetainsThroughKeys()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var events = new EventDispatcher();
        var retrieved = 0;
        events.Listen("eloquent.retrieved: " + typeof(Post).FullName, _ => { retrieved++; });
        var query = Model.Query<Country>(db);
        query.EventDispatcher = events;
        var countries = query.WithHasOneThrough<Post, User>("latest", configure: relation => relation.LatestOfMany()).OrderBy("id").Get();
        Assert.Equal(2, db.ReaderCount);
        Assert.Equal(3, retrieved);
        Assert.Equal(3L, Assert.IsType<Post>(countries[0].GetRelation("latest")).GetKey());
        Assert.Equal(7L, Assert.IsType<Post>(countries[1].GetRelation("latest")).GetKey());
        Assert.Null(countries[2].GetRelation("latest"));
        Assert.Equal(8L, Assert.IsType<Post>(countries[3].GetRelation("latest")).GetKey());
        Assert.Equal(2L, Assert.IsType<Post>(countries[1].GetRelation("latest"))["laravel_through_key"]);
    }

    [Fact]
    public void ExistenceCountAndAggregateProjectionUseOnlyTheWinner()
    {
        using var db = OpenDatabase();
        var countries = Model.Query<Country>(db).WhereHasOneThrough<Post, User>(relation =>
        {
            relation.LatestOfMany(); relation.Where("posts.price", ">", 15);
        }).Get();
        Assert.Equal(1L, Assert.Single(countries).GetKey());
        Assert.Empty(Model.Query<Country>(db).WhereHasOneThrough<Post, User>(relation => relation.LatestOfMany(), count: 2).Get());
        var projected = Model.Query<Country>(db).WithThroughCount<Post, User>("current", relation => relation.OfMany("price"))
            .WithThroughExists<Post, User>("current", relation => relation.OfMany("price")).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 1L, 0L, 0L }, projected.Select(country => country["current_count"]));
        Assert.Equal(new object?[] { true, true, false, false }, projected.Select(country => country["current_exists"]));
    }

    [Fact]
    public void SelfReferencingExistenceKeepsAllThreeTableRolesSeparate()
    {
        using var db = OpenDatabase();
        var users = Model.Query<User>(db).WhereHasOneThrough<User, User>(relation => relation.LatestOfMany(),
            "country_id", "id", "id", "id").OrderBy("users.id").Get();
        Assert.Equal(new object?[] { 1L, 2L, 4L }, users.Select(user => user.GetKey()));
    }

    [Fact]
    public void CallbackCanJoinAnAdditionalTableToEveryIntermediateCandidateQuery()
    {
        using var db = OpenDatabase();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE states (user_id INTEGER, type TEXT); INSERT INTO states VALUES (2,'foo')";
        command.ExecuteNonQuery();
        var relation = Parent(db).HasOneThrough<Post, User>(db).OfMany("price", "max", candidate =>
        {
            candidate.QueryBuilder.Join("states", "users.id", "states.user_id").Where("states.type", "foo");
        });
        Assert.Equal(2L, relation.GetResults()!.GetKey());
    }

    [Fact]
    public void NullAggregatesDefaultsAndClonesRetainSelectionSemantics()
    {
        using var db = OpenDatabase();
        var missing = Model.Find<Country>(db, 4)!.HasOneThrough<Post, User>(db).OfMany("price")
            .WithDefault(new Dictionary<string, object?> { ["title"] = "Default" });
        Assert.False(missing.GetResults()!.Exists);
        var relation = Parent(db).HasOneThrough<Post, User>(db).LatestOfMany();
        var clone = relation.Clone();
        clone.Where("posts.id", 1);
        Assert.Null(clone.GetResults());
        Assert.Equal(3L, relation.GetResults()!.GetKey());
    }

    [Fact]
    public void CandidateReadsUseTheCallerTransaction()
    {
        using var db = OpenDatabase();
        var country = Parent(db);
        using (var transaction = db.BeginTransaction())
        {
            Model.Find<User>(db, 1, transaction)!.Delete(db, transaction);
            Assert.Equal(2L, country.HasOneThrough<Post, User>(db, transaction: transaction).LatestOfMany().GetResults()!.GetKey());
            transaction.Rollback();
        }
        Assert.Equal(3L, country.HasOneThrough<Post, User>(db).LatestOfMany().GetResults()!.GetKey());
    }

    private static Country Parent(SqliteConnection db) => Model.Find<Country>(db, 1)!;
    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE countries (id INTEGER PRIMARY KEY, code TEXT);
            INSERT INTO countries VALUES (1,'us'),(2,'ca'),(3,'empty'),(4,'null');
            CREATE TABLE users (id INTEGER PRIMARY KEY, country_id INTEGER, country_code TEXT, code TEXT, deleted_at TEXT);
            INSERT INTO users VALUES (1,1,'us','u1',NULL),(2,1,'us','u2',NULL),(3,1,'us','u3','2020-01-01'),
                (4,2,'ca','u4',NULL),(5,4,'null','u5',NULL);
            CREATE TABLE posts (id INTEGER PRIMARY KEY, user_id INTEGER, author_code TEXT, title TEXT, price INTEGER,
                score INTEGER, published TEXT, deleted_at TEXT);
            INSERT INTO posts VALUES (1,1,'u1','first',10,1,'2020-01-01',NULL),(2,2,'u2','second',20,2,'2020-01-02',NULL),
                (3,1,'u1','third',20,3,'2020-01-03',NULL),(4,3,'u3','trashed parent',50,4,'2020-01-04',NULL),
                (5,2,'u2','trashed related',70,5,'2020-01-05','2020-01-06'),(6,4,'u4','other',8,1,'2020-01-01',NULL),
                (7,4,'u4','other latest',8,2,'2020-01-02',NULL),(8,5,'u5','null price',NULL,NULL,'2020-01-01',NULL);
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
