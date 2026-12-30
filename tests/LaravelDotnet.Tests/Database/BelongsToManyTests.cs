using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// Integration/Database/EloquentBelongsToManyTest: testBasicCreateAndRetrieve, testAttachMethod,
// testDetachMethod, testCanUpdateExistingPivot, testOrderByPivotMethod, testPivotDoesntHavePrimaryKey.
public sealed class BelongsToManyTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed class Role : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
        protected override IReadOnlyCollection<string> Fillable => ["name", "code"];
    }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void AttachesIdsModelsAndCollectionsAndHydratesSeparatePivots()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var relation = user.BelongsToMany<Role>(db).WithPivot("flag");
        Assert.Equal("role_user", relation.PivotTable);
        relation.Attach(1, new Dictionary<string, object?> { ["flag"] = "first" });
        relation.Attach(Model.Find<Role>(db, 2)!);
        relation.AttachMany(new[] { 3L, 4L });
        var roles = relation.OrderBy("roles.id").Get();
        Assert.Equal(new object?[] { 1L, 2L, 3L, 4L }, roles.Select(role => role.GetKey()));
        var pivot = Assert.IsType<Pivot>(roles[0].GetRelation("pivot"));
        Assert.True(pivot.Exists);
        Assert.True(pivot.IsClean());
        Assert.Equal("role_user", pivot.Table);
        Assert.Equal("user_id", pivot.GetForeignKey());
        Assert.Equal("role_id", pivot.RelatedKeyName);
        Assert.Equal(1L, pivot["user_id"]);
        Assert.Equal(1L, pivot["role_id"]);
        Assert.Equal("first", pivot["flag"]);
        Assert.DoesNotContain("pivot_flag", roles[0].GetAttributes().Keys);
        Assert.Contains("\"pivot\":", roles[0].ToJson());
        Assert.Contains("\"flag\":\"first\"", roles[0].ToJson());
        Assert.Null(new User().BelongsToMany<Role>(db).First());
    }

    [Fact]
    public void PivotFiltersConstrainRetrievalUpdatesAndDetach()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var other = Model.Find<User>(db, 2)!;
        user.BelongsToMany<Role>(db).Attach(1, new Dictionary<string, object?> { ["flag"] = "a", ["rank"] = 2 });
        user.BelongsToMany<Role>(db).Attach(2, new Dictionary<string, object?> { ["flag"] = "b", ["rank"] = 1 });
        other.BelongsToMany<Role>(db).Attach(1, new Dictionary<string, object?> { ["flag"] = "a" });
        var ordered = user.BelongsToMany<Role>(db).OrderByPivot("rank").Get();
        Assert.Equal(new object?[] { 2L, 1L }, ordered.Select(role => role.GetKey()));
        var filtered = user.BelongsToMany<Role>(db).WherePivot("flag", "a").WithPivot("flag");
        Assert.Equal(1L, Assert.Single(filtered.Get()).GetKey());
        Assert.Equal(1, filtered.UpdateExistingPivot(1, new Dictionary<string, object?> { ["flag"] = "changed" }));
        Assert.Equal(0, filtered.Detach());
        Assert.Equal("a", Assert.IsType<Pivot>(other.BelongsToMany<Role>(db).WithPivot("flag").First()!.GetRelation("pivot"))["flag"]);
        Assert.Equal(0, user.BelongsToMany<Role>(db).DetachMany(Array.Empty<int>()));
        Assert.Equal(2, user.BelongsToMany<Role>(db).DetachMany(new[] { 1, 2 }));
        Assert.Equal(0, user.BelongsToMany<Role>(db).Count());
        Assert.Equal(1, other.BelongsToMany<Role>(db).Count());
        Assert.Equal(4, Model.Query<Role>(db).Count());
    }

    [Fact]
    public void DetachesModelsCollectionsAndAllRemainingLinks()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var relation = user.BelongsToMany<Role>(db);
        relation.AttachMany(Model.Query<Role>(db).Get());
        Assert.Equal(4, relation.Count());
        Assert.Equal(1, relation.Detach(Model.Find<Role>(db, 1)!));
        Assert.Equal(2, relation.DetachMany(new[] { Model.Find<Role>(db, 2)!, Model.Find<Role>(db, 3)! }));
        Assert.Equal(1, relation.Detach());
        Assert.Empty(relation.Get());
        Assert.Equal(4, Model.Query<Role>(db).Count());
    }

    [Fact]
    public void PivotModelsSaveRefreshAndDeleteByOriginalCompositeKeys()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var other = Model.Find<User>(db, 2)!;
        user.BelongsToMany<Role>(db).Attach(1, new Dictionary<string, object?> { ["flag"] = "original" });
        other.BelongsToMany<Role>(db).Attach(1, new Dictionary<string, object?> { ["flag"] = "other" });
        var pivot = Assert.IsType<Pivot>(user.BelongsToMany<Role>(db).WithPivot("flag").First()!.GetRelation("pivot"));
        pivot["role_id"] = 2L;
        pivot["flag"] = "changed";
        Assert.True(pivot.Save(db));
        Assert.True(pivot.IsClean());
        var fresh = Assert.IsType<Pivot>(pivot.Fresh(db));
        Assert.Equal("role_user", fresh.Table);
        Assert.Equal("changed", fresh["flag"]);
        pivot.Refresh(db);
        Assert.Equal(2L, pivot["role_id"]);
        Assert.True(pivot.Delete(db));
        Assert.False(pivot.Exists);
        Assert.Empty(user.BelongsToMany<Role>(db).Get());
        Assert.Equal("other", Assert.IsType<Pivot>(other.BelongsToMany<Role>(db).WithPivot("flag").First()!.GetRelation("pivot"))["flag"]);
    }

    [Fact]
    public void UsesConfiguredTimestampsAndAccessorNames()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var clock = new Clock();
        var relation = user.BelongsToMany<Role>(db).WithTimestamps("joined_at", "changed_at").WithPivot("flag").As("membership");
        relation.TimeProvider = clock;
        relation.Attach(1);
        var role = relation.First()!;
        var pivot = Assert.IsType<Pivot>(role.GetRelation("membership"));
        Assert.False(role.RelationLoaded("pivot"));
        Assert.Equal("2026-01-02 03:04:05", pivot["joined_at"]);
        Assert.Equal(pivot["joined_at"], pivot["changed_at"]);
        clock.Now = clock.Now.AddMinutes(1);
        relation.UpdateExistingPivot(1, new Dictionary<string, object?> { ["flag"] = "updated" });
        pivot.Refresh(db);
        Assert.Equal("2026-01-02 03:05:05", pivot["changed_at"]);
        clock.Now = clock.Now.AddMinutes(1);
        pivot["flag"] = "saved";
        pivot.Save(db);
        Assert.Equal("2026-01-02 03:06:05", pivot["changed_at"]);
        Assert.Equal("2026-01-02 03:04:05", pivot["joined_at"]);
    }

    [Fact]
    public void HonorsCustomTablesAndStringKeys()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        var relation = user.BelongsToMany<Role>(db, "memberships", "member_code", "role_code", "code", "code");
        relation.Attach(Model.Find<Role>(db, 1)!);
        Assert.Equal(1L, Assert.Single(relation.Get()).GetKey());
        var pivot = Assert.IsType<Pivot>(relation.First()!.GetRelation("pivot"));
        Assert.Equal("u1", pivot["member_code"]);
        Assert.Equal("r1", pivot["role_code"]);
        Assert.Equal(1, relation.Detach("r1"));
        Assert.Empty(relation.Get());
    }

    [Fact]
    public void AppliesRelatedSoftDeleteScopesWithoutAmbiguousColumnNames()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        user.BelongsToMany<Role>(db).AttachMany(new[] { 1, 2 });
        Model.Find<Role>(db, 2)!.Delete(db);
        Assert.Equal(1, user.BelongsToMany<Role>(db).Count());
        Assert.Equal(2, user.BelongsToMany<Role>(db).WithTrashed().Count());
        Assert.Equal(2L, user.BelongsToMany<Role>(db).OnlyTrashed().First()!.GetKey());
        Assert.Equal(1L, user.BelongsToMany<Role>(db).Find(1)!.GetKey());
    }

    [Fact]
    public void SavesRelatedModelsAndRollsBackWithTheCallerTransaction()
    {
        using var db = OpenDatabase();
        var user = Model.Find<User>(db, 1)!;
        using (var transaction = db.BeginTransaction())
        {
            var relation = user.BelongsToMany<Role>(db, transaction: transaction);
            var role = relation.Create(new Dictionary<string, object?> { ["name"] = "Created", ["code"] = "created" });
            Assert.True(role.Exists);
            Assert.Equal(1, relation.Count());
            var saved = new Role();
            saved["name"] = "Saved";
            Assert.Same(saved, relation.Save(saved));
            Assert.Equal(2, relation.Count());
            transaction.Rollback();
        }
        Assert.Equal(4, Model.Query<Role>(db).Count());
        Assert.Empty(user.BelongsToMany<Role>(db).Get());
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE roles (id INTEGER PRIMARY KEY, code TEXT, name TEXT, deleted_at TEXT); " +
            "CREATE TABLE role_user (user_id INTEGER, role_id INTEGER, flag TEXT, rank INTEGER, " +
            "created_at TEXT, updated_at TEXT, joined_at TEXT, changed_at TEXT, deleted_at TEXT, UNIQUE(user_id,role_id)); " +
            "CREATE TABLE memberships (member_code TEXT, role_code TEXT); " +
            "INSERT INTO users VALUES (1,'u1'),(2,'u2'); " +
            "INSERT INTO roles (id,code,name) VALUES (1,'r1','First'),(2,'r2','Second'),(3,'r3','Third'),(4,'r4','Fourth')";
        command.ExecuteNonQuery();
        return db;
    }
}
