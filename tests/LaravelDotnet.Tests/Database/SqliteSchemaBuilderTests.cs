using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public sealed class SqliteSchemaBuilderTests
{
    [Fact]
    public void ListsTablesAcrossSchemasAndViewDefinitions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "create table users(id integer primary key autoincrement); create view names as select id from users; attach ':memory:' as other; create table other.posts(id); create temp table scratch(id)";
        command.ExecuteNonQuery();
        var schema = new SqliteSchemaBuilder(db);
        Assert.Equal(new[] { "main.users", "other.posts", "temp.scratch" }, schema.GetTableListing());
        Assert.Equal(new[] { "users" }, schema.GetTableListing("main", false));
        var view = Assert.Single(schema.GetViews());
        Assert.Equal("names", view.Name);
        Assert.Equal("main", view.Schema);
        Assert.Contains("select id from users", view.Definition);
        Assert.Empty(schema.GetTables("missing"));
    }

    [Fact]
    public void RenamesAndDropsColumnsAndIndexes()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new SqliteSchemaBuilder(db);
        schema.Create("users", table =>
        {
            table.Id();
            table.String("name");
            table.Text("notes").Nullable();
            table.Index(new[] { "name" }, "name_lookup");
        });
        schema.RenameColumn("users", "name", "display\"name");
        Assert.True(schema.HasColumn("users", "display\"name"));
        Assert.True(schema.HasIndex("users", new[] { "display\"name" }));
        Assert.Throws<SqliteException>(() => schema.DropColumns("users", "notes", "missing"));
        Assert.True(schema.HasColumn("users", "notes"));
        schema.DropIndex("name_lookup");
        Assert.False(schema.HasIndex("users", "name_lookup"));
        schema.DropColumns("users", "notes", "display\"name");
        Assert.Equal(new[] { "id" }, schema.GetColumnListing("users"));
    }

    [Fact]
    public void CreatesNamedIndexesAtomicallyWithTables()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new SqliteSchemaBuilder(db);
        schema.Create("users", table =>
        {
            table.Id();
            table.String("email");
            table.Unique(new[] { "email" }, "unique_user_email");
            table.Index(new[] { "id", "email" });
        });
        Assert.True(schema.HasIndex("users", "unique_user_email", "unique"));
        Assert.True(schema.HasIndex("users", "users_id_email_index"));
        schema.Table("users", table => table.Index(new[] { "email" }, "email_lookup"));
        Assert.True(schema.HasIndex("users", "email_lookup"));
        Assert.Throws<SqliteException>(() => schema.Create("failed", table =>
        {
            table.Id();
            table.Index(new[] { "id" }, "email_lookup");
        }));
        Assert.False(schema.HasTable("failed"));
    }

    [Fact]
    public void CreatesGeneratedColumnsAndCollations()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new SqliteSchemaBuilder(db);
        schema.Create("products", table =>
        {
            table.String("name").Collation("nocase");
            table.Integer("price");
            table.Integer("double_price").VirtualAs("price * 2");
            table.Integer("triple_price").StoredAs("price * 3");
        });
        using var command = db.CreateCommand();
        command.CommandText = "insert into products(name,price) values ('Widget',4)";
        command.ExecuteNonQuery();
        var row = Assert.Single(new SqliteQueryBuilder("products").Where("name", "widget").Get(db));
        Assert.Equal(8L, row["double_price"]);
        Assert.Equal(12L, row["triple_price"]);
        var columns = schema.GetColumns("products");
        Assert.Equal("virtual", columns[2].Generation);
        Assert.Equal("stored", columns[3].Generation);
        Assert.Throws<InvalidOperationException>(() => schema.Create("invalid", table =>
            table.Integer("value").StoredAs("1 + 1").Default(0)));
        Assert.False(schema.HasTable("invalid"));
    }

    [Fact]
    public void MapsAdditionalLaravelColumnTypesToSqlite()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new SqliteSchemaBuilder(db);
        schema.Create("types", table =>
        {
            table.TinyInteger("tiny");
            table.SmallInteger("small");
            table.MediumInteger("medium");
            table.UnsignedBigInteger("unsigned");
            table.Float("float_value");
            table.Double("double_value");
            table.Decimal("amount", 12, 4);
            table.Char("code", 10);
            table.Json("payload");
            table.Jsonb("binary_payload");
            table.Uuid("uuid");
            table.Ulid("ulid");
            table.Date("day");
            table.Time("time_value");
            table.Year("year_value");
            table.Timestamps();
            table.SoftDeletes();
        });
        var columns = schema.GetColumns("types").ToDictionary(column => column.Name);
        Assert.Equal("integer", columns["unsigned"].Type);
        Assert.Equal("numeric", columns["amount"].Type);
        Assert.Equal("float", columns["float_value"].Type);
        Assert.Equal("double", columns["double_value"].Type);
        Assert.Equal("text", columns["payload"].Type);
        Assert.Equal("text", columns["binary_payload"].Type);
        Assert.Equal("varchar", columns["uuid"].Type);
        Assert.Equal("varchar", columns["ulid"].Type);
        Assert.Equal("date", columns["day"].Type);
        Assert.Equal("time", columns["time_value"].Type);
        Assert.True(columns["created_at"].Nullable);
        Assert.True(columns["updated_at"].Nullable);
        Assert.True(columns["deleted_at"].Nullable);
    }

    [Fact]
    public void AddsColumnsAtomicallyAndPreservesCallerTransactions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new SqliteSchemaBuilder(db);
        schema.Create("users", table => table.Id());
        schema.Table("users", table => { table.String("name").Default("unknown"); table.Text("notes").Nullable(); });
        Assert.True(schema.HasColumns("users", ["name", "notes"]));
        Assert.Throws<SqliteException>(() => schema.Table("users", table =>
        {
            table.Text("first").Nullable();
            table.Text("name").Nullable();
        }));
        Assert.False(schema.HasColumn("users", "first"));
        using (var transaction = db.BeginTransaction())
        {
            new SqliteSchemaBuilder(db, transaction).Table("users", table => table.Text("temporary").Nullable());
            transaction.Rollback();
        }
        Assert.False(schema.HasColumn("users", "temporary"));
    }

    [Fact]
    public void InfersForeignIdTablesUsingExistingPluralization()
    {
        using var db = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        db.Open();
        var schema = new SqliteSchemaBuilder(db);
        schema.Create("people", table => table.Id());
        schema.Create("users", table => table.Id());
        schema.Create("posts", table =>
        {
            table.Id();
            table.ForeignId("person_id").Constrained().CascadeOnDelete();
            table.ForeignId("author_id").Nullable().Constrained("users").NullOnDelete();
        });
        var keys = schema.GetForeignKeys("posts");
        Assert.Contains(keys, key => key.ForeignTable == "people" && key.Columns.SequenceEqual(new[] { "person_id" }));
        Assert.Contains(keys, key => key.ForeignTable == "users" && key.OnDelete == "set null");
        Assert.Equal("integer", schema.GetColumnType("posts", "person_id"));
        Assert.True(schema.GetColumns("posts").Single(column => column.Name == "author_id").Nullable);
    }

    [Fact]
    public void CreatesAndEnforcesForeignKeyBlueprints()
    {
        using var db = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        db.Open();
        var schema = new SqliteSchemaBuilder(db);
        schema.Create("parents", table => { table.Integer("a"); table.Integer("b"); table.Primary("a", "b"); });
        schema.Create("children", table =>
        {
            table.Integer("x");
            table.Integer("y");
            table.Foreign("x", "y").References("a", "b").On("parents").CascadeOnDelete().CascadeOnUpdate();
        });
        Assert.Equal("cascade", Assert.Single(schema.GetForeignKeys("children")).OnDelete);
        using var command = db.CreateCommand();
        command.CommandText = "insert into parents values (1,2); insert into children values (1,2); delete from parents";
        command.ExecuteNonQuery();
        Assert.Equal(0L, new SqliteQueryBuilder("children").Count(db));
        command.CommandText = "insert into children values (9,9)";
        Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
        Assert.Throws<InvalidOperationException>(() => schema.Create("invalid", table =>
        {
            table.Integer("x");
            table.Foreign("x").References("a", "b").On("parents");
        }));
        Assert.False(schema.HasTable("invalid"));
    }

    [Fact]
    public void EnforcesCompositeAndColumnConstraints()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new SqliteSchemaBuilder(db);
        schema.Create("memberships", table =>
        {
            table.Integer("user_id");
            table.Integer("team_id");
            table.String("token").Unique();
            table.Primary("user_id", "team_id");
            table.Unique("team_id", "user_id");
        });
        Assert.True(schema.HasIndex("memberships", new[] { "user_id", "team_id" }, "primary"));
        Assert.True(schema.HasIndex("memberships", new[] { "team_id", "user_id" }, "unique"));
        Assert.True(schema.HasIndex("memberships", new[] { "token" }, "unique"));
        using var command = db.CreateCommand();
        command.CommandText = "insert into memberships values (1,2,'a')";
        command.ExecuteNonQuery();
        Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
        command.CommandText = "insert into memberships values (2,2,'a')";
        Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
    }

    [Fact]
    public void CreatesTablesFromTypedBlueprints()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var schema = new SqliteSchemaBuilder(db);
        schema.Create("users", table =>
        {
            table.Id();
            table.String("name").Default("O'Reilly");
            table.Boolean("active").Default(true);
            table.Text("notes").Nullable();
            table.DateTime("created_at").Default(new SqlExpression("CURRENT_TIMESTAMP"));
        });
        var columns = schema.GetColumns("users");
        Assert.Equal("varchar", columns[1].Type);
        Assert.Equal("'O''Reilly'", columns[1].Default);
        Assert.True(columns[3].Nullable);
        Assert.Equal("CURRENT_TIMESTAMP", columns[4].Default);
        using var command = db.CreateCommand();
        command.CommandText = "insert into users default values; select name from users";
        Assert.Equal("O'Reilly", command.ExecuteScalar());
        Assert.Throws<InvalidOperationException>(() => schema.Create("empty", _ => { }));
        Assert.False(schema.HasTable("empty"));
    }

    [Fact]
    public void RenamesAndDropsQuotedTablesWithinTransactions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "create table users(id); insert into users values (1); attach ':memory:' as other; create table other.posts(id)";
        command.ExecuteNonQuery();
        var schema = new SqliteSchemaBuilder(db);
        schema.Rename("users", "new\"users");
        Assert.False(schema.HasTable("users"));
        Assert.True(schema.HasTable("new\"users"));
        using (var transaction = db.BeginTransaction())
        {
            new SqliteSchemaBuilder(db, transaction).Drop("new\"users");
            transaction.Rollback();
        }
        Assert.True(schema.HasTable("new\"users"));
        schema.Drop("other.posts");
        Assert.False(schema.HasTable("other.posts"));
        schema.DropIfExists("missing");
        Assert.Throws<SqliteException>(() => schema.Drop("missing"));
        schema.Drop("new\"users");
        Assert.False(schema.HasTable("new\"users"));
    }

    [Fact]
    public void InspectsCompositeForeignKeysAndReferentialActions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "create table parents(a, b, primary key(a,b)); create table children(x, y, foreign key(x,y) references parents(a,b) on update cascade on delete set null)";
        command.ExecuteNonQuery();
        var schema = new SqliteSchemaBuilder(db);
        var key = Assert.Single(schema.GetForeignKeys("children"));
        Assert.Equal(new[] { "x", "y" }, key.Columns);
        Assert.Equal("parents", key.ForeignTable);
        Assert.Equal(new[] { "a", "b" }, key.ForeignColumns);
        Assert.Equal("cascade", key.OnUpdate);
        Assert.Equal("set null", key.OnDelete);
        Assert.Null(key.Name);
        Assert.True(schema.HasForeignKey("children", ["x", "y"]));
        Assert.False(schema.HasForeignKey("children", ["y", "x"]));
        Assert.Empty(schema.GetForeignKeys("missing"));
    }

    [Fact]
    public void InspectsNamedUniqueAndPrimaryIndexes()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "create table users(id integer primary key, email text unique, team text); create index users_team_email on users(team, email); create table memberships(user_id, team_id, primary key(user_id, team_id))";
        command.ExecuteNonQuery();
        var schema = new SqliteSchemaBuilder(db);
        Assert.True(schema.HasIndex("users", "USERS_TEAM_EMAIL"));
        Assert.True(schema.HasIndex("users", new[] { "email" }, "unique"));
        Assert.True(schema.HasIndex("users", new[] { "id" }, "primary"));
        Assert.True(schema.HasIndex("users", new[] { "team", "email" }));
        Assert.False(schema.HasIndex("users", new[] { "email", "team" }));
        Assert.False(schema.HasIndex("users", "users_team_email", "unique"));
        Assert.True(schema.HasIndex("memberships", new[] { "user_id", "team_id" }, "primary"));
        Assert.Single(schema.GetIndexes("memberships"), index => index.Primary);
        Assert.Empty(schema.GetIndexes("missing"));
    }

    [Fact]
    public void ReportsColumnDefinitionsDefaultsAndGeneration()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "create table products(id integer primary key, name varchar(100) not null default 'untitled', price numeric(10,2), doubled numeric generated always as (price * 2) stored)";
        command.ExecuteNonQuery();
        var schema = new SqliteSchemaBuilder(db);
        var columns = schema.GetColumns("products");
        Assert.Equal(1, columns[0].PrimaryKeyPosition);
        Assert.False(columns[1].Nullable);
        Assert.Equal("'untitled'", columns[1].Default);
        Assert.True(columns[2].Nullable);
        Assert.Equal("stored", columns[3].Generation);
        Assert.Equal("varchar", schema.GetColumnType("products", "NAME"));
        Assert.Equal("numeric(10,2)", schema.GetColumnType("products", "price", true));
        Assert.Throws<InvalidOperationException>(() => schema.GetColumnType("products", "missing"));
    }

    [Fact]
    public void InspectsTablesViewsAndColumnsCaseInsensitively()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "create table users(id integer primary key, name text, upper_name text generated always as (upper(name)) virtual); create view names as select name from users; attach ':memory:' as other; create table other.posts(id)";
        command.ExecuteNonQuery();
        var schema = new SqliteSchemaBuilder(db);
        Assert.True(schema.HasTable("USERS"));
        Assert.False(schema.HasTable("names"));
        Assert.True(schema.HasView("names"));
        Assert.False(schema.HasView("users"));
        Assert.True(schema.HasTable("other.posts"));
        Assert.Equal(new[] { "id", "name", "upper_name" }, schema.GetColumnListing("users"));
        Assert.True(schema.HasColumn("users", "NAME"));
        Assert.True(schema.HasColumns("users", ["id", "UPPER_NAME"]));
        Assert.False(schema.HasColumns("users", ["id", "missing"]));
        Assert.Empty(schema.GetColumnListing("missing"));
        Assert.False(schema.HasTable("users' or 1=1 --"));
    }
}
