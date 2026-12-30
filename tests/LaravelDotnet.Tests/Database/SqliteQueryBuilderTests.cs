using LaravelDotnet.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

public class SqliteQueryBuilderTests
{
    [Theory]
    [InlineData("users", "*", "select * from \"users\"")]
    [InlineData("public.users", "*", "select * from \"public\".\"users\"")]
    [InlineData("some\"table", "*", "select * from \"some\"\"table\"")]
    [InlineData("baz", "x.y as foo.bar", "select \"x\".\"y\" as \"foo.bar\" from \"baz\"")]
    [InlineData("baz", "w x.y.z as foo.bar", "select \"w x\".\"y\".\"z\" as \"foo.bar\" from \"baz\"")]
    public void CompilesLaravelProjections(string table, string column, string expected)
    {
        Assert.Equal(expected, new SqliteQueryBuilder(table).Select(column).ToSql());
    }

    [Fact]
    public void AddsColumnsInOrderAndSkipsPreviouslySelectedNames()
    {
        var query = new SqliteQueryBuilder("users")
            .Select("foo").AddSelect("bar").AddSelect("baz", "boom").AddSelect("bar");
        Assert.Equal("select \"foo\", \"bar\", \"baz\", \"boom\" from \"users\"", query.ToSql());
    }

    [Fact]
    public void DistinguishesImplicitAndExplicitWildcardProjections()
    {
        var query = new SqliteQueryBuilder("users");
        Assert.Equal("select * from \"users\"", query.ToSql());
        Assert.Equal("select \"name\" from \"users\"", query.AddSelect("name").ToSql());
        Assert.Equal("select *, \"name\" from \"users\"", query.Select("*").AddSelect("name").ToSql());
    }

    [Fact]
    public void OrdersByMultipleColumnsAndReplacesOrClearsTheOrdering()
    {
        var query = new SqliteQueryBuilder("users").OrderBy("email").OrderBy("age", "DESC");
        Assert.Equal("select * from \"users\" order by \"email\" asc, \"age\" desc", query.ToSql());
        Assert.Equal("select * from \"users\" order by \"email\" desc", query.Reorder("email", "desc").ToSql());
        Assert.Equal("select * from \"users\"", query.Reorder().ToSql());
        Assert.Equal("select * from \"users\" order by \"name\" desc", query.OrderByDesc("name").ToSql());
    }

    [Fact]
    public void RejectsInvalidDirectionWithoutChangingExistingOrders()
    {
        var query = new SqliteQueryBuilder("users").OrderBy("name");
        Assert.Throws<ArgumentException>(() => query.OrderBy("age", "asec"));
        Assert.Throws<ArgumentException>(() => query.Reorder("age", "asec"));
        Assert.Equal("select * from \"users\" order by \"name\" asc", query.ToSql());
    }

    [Fact]
    public void AllowsOffsetWithoutAnExplicitLimit()
    {
        var query = new SqliteQueryBuilder("users").Limit(5).Limit(-1).Offset(-2);
        Assert.Equal("select * from \"users\" limit 5 offset 0", query.ToSql());
        Assert.Equal("select * from \"users\" limit -1 offset 3", query.Limit(null).Offset(3).ToSql());
    }

    [Theory]
    [InlineData(2, 15, 15)]
    [InlineData(0, 15, 0)]
    [InlineData(-2, 15, 0)]
    [InlineData(2, 0, 0)]
    [InlineData(0, 0, 0)]
    [InlineData(-2, 0, 0)]
    public void SelectsTheRequestedPage(int page, int size, int offset)
    {
        var query = new SqliteQueryBuilder("users").ForPage(page, size);
        Assert.Equal($"select * from \"users\" limit {size} offset {offset}", query.ToSql());
    }

    [Fact]
    public void GroupsByOneOrMoreColumns()
    {
        var users = new SqliteQueryBuilder("users");
        Assert.Equal("select * from \"users\" group by \"email\"", users.GroupBy("email").ToSql());
        var expected = "select * from \"users\" group by \"id\", \"email\"";
        Assert.Equal(expected, new SqliteQueryBuilder("users").GroupBy("id", "email").ToSql());
        Assert.Equal(expected, new SqliteQueryBuilder("users").GroupBy(new[] { "id", "email" }).ToSql());
    }

    [Fact]
    public void GroupsNestedHavingsAndImportsOnlyTheirBindings()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var users = new SqliteQueryBuilder("users").Having("email", "foo").OrHaving(group =>
            group.Where("id", "ignored").Having("name", "bar").Having("age", 25));
        using var command = users.CreateCommand(db);
        Assert.Equal("select * from \"users\" having \"email\" = @h0 or (\"name\" = @h1 and \"age\" = @h2)", command.CommandText);
        Assert.Equal(3, command.Parameters.Count);
        Assert.Equal("foo", command.Parameters["@h0"].Value);
        Assert.Equal("bar", command.Parameters["@h1"].Value);
        Assert.Equal(25, command.Parameters["@h2"].Value);
        users.Having(group => group.Where("id", 1));
        Assert.Equal(command.CommandText, users.ToSql());
        users.Having(group => group.Having(inner => inner.Having("active", true)));
        Assert.EndsWith(" and ((\"active\" = @h3))", users.ToSql());
    }

    [Fact]
    public void CompilesChainedHavingNullChecks()
    {
        var users = new SqliteQueryBuilder("users");
        Assert.Equal("select * from \"users\" having \"email\" is null", users.HavingNull("email").ToSql());
        Assert.Equal("select * from \"users\" having \"email\" is null and \"phone\" is null", users.HavingNull("phone").ToSql());
        Assert.Equal("select * from \"users\" having \"email\" is null or \"phone\" is null",
            new SqliteQueryBuilder("users").OrHavingNull("email").OrHavingNull("phone").ToSql());

        users = new SqliteQueryBuilder("users");
        Assert.Equal("select * from \"users\" having \"email\" is not null", users.HavingNotNull("email").ToSql());
        Assert.Equal("select * from \"users\" having \"email\" is not null and \"phone\" is not null", users.HavingNotNull("phone").ToSql());
        Assert.Equal("select * from \"users\" having \"email\" is not null or \"phone\" is not null",
            new SqliteQueryBuilder("users").OrHavingNotNull("email").OrHavingNotNull("phone").ToSql());
    }

    [Fact]
    public void FiltersGroupedAliasesByNullability()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(email); insert into users values (null), (null), ('a'), ('b')";
        setup.ExecuteNonQuery();
        SqliteQueryBuilder Groups() => new SqliteQueryBuilder("users").Select("email as foo_email").GroupBy("email");
        Assert.Equal(1L, Groups().HavingNull("foo_email").Count(db));
        Assert.Equal(2L, Groups().HavingNotNull("foo_email").Count(db));
    }

    [Fact]
    public void CompilesAndExecutesRandomOrdering()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id); insert into users values (1), (2), (3)";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").InRandomOrder();
        Assert.Equal("select * from \"users\" order by RANDOM()", query.ToSql());
        Assert.Equal(new object?[] { 1L, 2L, 3L }, query.Get(db).Select(row => row["id"]).Order());
        Assert.Equal("select * from \"users\" order by \"id\" asc", query.Reorder("id").ToSql());
    }

    [Fact]
    public void TraversesCursorPagesUsingSelectedAliasesAndExpressions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id); insert into users values (1), (2), (3), (4)";
        setup.ExecuteNonQuery();
        SqliteQueryBuilder Users() => new SqliteQueryBuilder("users").Select("id as user_id")
            .SelectRaw("id + ? as rank", 10).OrderBy("rank").OrderBy("user_id");
        var first = Users().CursorPaginate(db, 2);
        Assert.Equal(12L, first.NextCursor!.Parameter("rank"));
        var secondQuery = Users();
        var second = secondQuery.CursorPaginate(db, 2, first.NextCursor);
        Assert.Equal(new object?[] { 3L, 4L }, second.Items.Select(row => row["user_id"]));
        Assert.Contains("id + @s0 > @p0", secondQuery.ToSql());
        Assert.Contains("\"id\" > @p2", secondQuery.ToSql());
        var previous = Users().CursorPaginate(db, 2, second.PreviousCursor);
        Assert.Equal(new object?[] { 1L, 2L }, previous.Items.Select(row => row["user_id"]));
    }

    [Fact]
    public void TraversesCursorPagesWithMixedColumnDirections()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id, team); insert into users values (1,'a'), (2,'a'), (3,'b'), (4,'b'), (5,'c')";
        setup.ExecuteNonQuery();
        SqliteQueryBuilder Users() => new SqliteQueryBuilder("users").OrderBy("team").OrderByDesc("id");
        var first = Users().CursorPaginate(db, 2);
        Assert.Equal(new object?[] { 2L, 1L }, first.Items.Select(row => row["id"]));
        var second = Users().CursorPaginate(db, 2, first.NextCursor);
        Assert.Equal(new object?[] { 4L, 3L }, second.Items.Select(row => row["id"]));
        var last = Users().CursorPaginate(db, 2, second.NextCursor);
        Assert.Equal(5L, Assert.Single(last.Items)["id"]);
        Assert.Null(last.NextCursor);
        var previous = Users().CursorPaginate(db, 2, second.PreviousCursor);
        Assert.Equal(new object?[] { 2L, 1L }, previous.Items.Select(row => row["id"]));
        Assert.Null(previous.PreviousCursor);
        Assert.Throws<InvalidOperationException>(() => new SqliteQueryBuilder("users").CursorPaginate(db));
    }

    [Fact]
    public void PaginatesGroupedResultsWithTotals()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(team); insert into users values ('a'), ('a'), ('b'), ('c')";
        setup.ExecuteNonQuery();
        var page = new SqliteQueryBuilder("users").Select("team").GroupBy("team").OrderBy("team").Paginate(db, 2, 2);
        Assert.Equal(3, page.Total);
        Assert.Equal(2, page.LastPage);
        Assert.Equal("c", Assert.Single(page.Items)["team"]);
        Assert.Equal(3, page.FirstItem);
        Assert.Equal(3, page.LastItem);
    }

    [Fact]
    public void CountsPaginationTotalsWithoutChangingThePageQuery()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(team); insert into users values ('a'), ('a'), ('b'), ('b'), ('c')";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").Select("team").SelectRaw("count(*) + ? as total", 1)
            .GroupBy("team").Having("total", ">", 2).OrderByRaw("team = ? desc", "b").ForPage(2, 1);
        var before = query.ToSql();
        Assert.Equal(2L, query.GetCountForPagination(db));
        Assert.Equal(before, query.ToSql());
        Assert.Single(query.Get(db));
        var plain = new SqliteQueryBuilder("users").SelectRaw("?", "ignored").OrderByRaw("?", "ignored").ForPage(3, 1);
        Assert.Equal(5L, plain.GetCountForPagination(db));
        Assert.Equal(3L, new SqliteQueryBuilder("users").Distinct().GetCountForPagination(db, "team as label"));
    }

    [Fact]
    public void SelectsRawAggregatesAndBoundExpressions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(team); insert into users values ('a'), ('a'), ('b')";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").Select("team").SelectRaw("count(*) + ? as total", 1)
            .GroupBy("team").Having("total", ">", 2);
        Assert.Equal("select \"team\", count(*) + @s0 as total from \"users\" group by \"team\" having \"total\" > @h0", query.ToSql());
        var rows = query.Get(db);
        Assert.Single(rows);
        Assert.Equal(3L, rows[0]["total"]);
        using var replaced = query.Select("team").CreateCommand(db);
        Assert.False(replaced.Parameters.Contains("@s0"));
        var nested = new SqliteQueryBuilder("users").Where(group => group.SelectRaw("?", "ignored").Where("team", "a"));
        using var command = nested.CreateCommand(db);
        Assert.Single(command.Parameters.Cast<System.Data.Common.DbParameter>());
        Assert.Equal(2L, nested.Count(db));
    }

    [Fact]
    public void EmbedsExplicitSqlExpressionsWithoutBindingThem()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("orders")
            .WhereRowValues(["last_update", "order_number"], "<", [1, new SqlExpression("2")]);
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"orders\" where (\"last_update\", \"order_number\") < (@p0, 2)", command.CommandText);
        Assert.Single(command.Parameters.Cast<System.Data.Common.DbParameter>());
        Assert.Equal(1, command.Parameters["@p0"].Value);
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table orders(last_update, order_number); insert into orders values (1,1), (1,2), (2,1)";
        setup.ExecuteNonQuery();
        Assert.Equal(1L, query.Count(db));
        Assert.Equal(1L, new SqliteQueryBuilder("orders").Where("order_number", new SqlExpression("last_update + 1")).Count(db));
        var grouped = new SqliteQueryBuilder("orders").GroupBy("last_update")
            .Having("last_update", "<", new SqlExpression("2"));
        Assert.Equal(1L, grouped.Count(db));
        using var groupedCommand = grouped.CreateCommand(db);
        Assert.Empty(groupedCommand.Parameters.Cast<System.Data.Common.DbParameter>());
    }

    [Fact]
    public void ComparesRowValuesAndValidatesBeforeBinding()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("orders").WhereRowValues(["last_update", "order_number"], "<", [1, 2]);
        Assert.Equal("select * from \"orders\" where (\"last_update\", \"order_number\") < (@p0, @p1)", query.ToSql());
        query = new SqliteQueryBuilder("orders").Where("company_id", 1)
            .OrWhereRowValues(["last_update", "order_number"], "<", [1, 2]);
        Assert.Equal("select * from \"orders\" where \"company_id\" = @p0 or (\"last_update\", \"order_number\") < (@p1, @p2)", query.ToSql());
        var before = query.ToSql();
        Assert.Throws<ArgumentException>(() => query.WhereRowValues(["last_update"], "<", [1, 2]));
        Assert.Throws<ArgumentException>(() => query.WhereRowValues(["last_update", "order_number"], "< (1, 2) or 1=1", [1, 2]));
        Assert.Equal(before, query.ToSql());
        using var command = query.CreateCommand(db);
        Assert.Equal(3, command.Parameters.Count);
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table orders(last_update, order_number); insert into orders values (1,1), (1,2), (2,1)";
        setup.ExecuteNonQuery();
        Assert.Equal(1L, new SqliteQueryBuilder("orders")
            .WhereRowValues(["last_update", "order_number"], "<", [1, 2]).Count(db));
    }

    [Fact]
    public void CombinesAlternativeMultiColumnFilters()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(first_name, last_name, email); insert into users values ('Taylor','other','other'), ('other','Otwell','Otwell'), ('other','Otwell','other'), ('other','other','other')";
        setup.ExecuteNonQuery();
        string[] columns = ["last_name", "email"];
        SqliteQueryBuilder Users() => new SqliteQueryBuilder("users").Where("first_name", "Taylor");
        Assert.Equal(2L, Users().OrWhereAll(columns, "like", "%Otwell%").Count(db));
        Assert.Equal(3L, Users().OrWhereAny(columns, "Otwell").Count(db));
        Assert.Equal(2L, Users().OrWhereNone(columns, "Otwell").Count(db));
        Action<SqliteQueryBuilder>[] callbacks = [q => q.Where("last_name", "Otwell"), q => q.Where("email", "Otwell")];
        Assert.Equal(2L, Users().OrWhereAll(callbacks).Count(db));
        Assert.Equal(3L, Users().OrWhereAny(callbacks).Count(db));
        Assert.Equal(2L, Users().OrWhereNone(callbacks).Count(db));
    }

    [Fact]
    public void FiltersAnyAllOrNoneOfMultipleColumns()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(last_name, email); insert into users values ('Otwell','Otwell'), ('Otwell','other'), ('other','other')";
        setup.ExecuteNonQuery();
        string[] columns = ["last_name", "email"];
        Assert.Equal(2L, new SqliteQueryBuilder("users").WhereAny(columns, "like", "%Otwell%").Count(db));
        Assert.Equal(1L, new SqliteQueryBuilder("users").WhereAll(columns, "Otwell").Count(db));
        Assert.Equal(1L, new SqliteQueryBuilder("users").WhereNone(columns, "Otwell").Count(db));
        Assert.Equal(1L, new SqliteQueryBuilder("users").WhereAll(columns, "not like", "%Otwell%").Count(db));
        Action<SqliteQueryBuilder>[] callbacks = [q => q.Where("last_name", "Otwell"), q => q.Where("email", "Otwell")];
        Assert.Equal(2L, new SqliteQueryBuilder("users").WhereAny(callbacks).Count(db));
        Assert.Equal(1L, new SqliteQueryBuilder("users").WhereAll(callbacks).Count(db));
        Assert.Equal(1L, new SqliteQueryBuilder("users").WhereNone(callbacks).Count(db));
    }

    [Fact]
    public void OrdersByRawExpressionsAndClearsReplacedBindings()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").OrderBy("email").OrderByRaw("\"age\" ? desc", "foo");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" order by \"email\" asc, \"age\" @o0 desc", command.CommandText);
        Assert.Equal("foo", command.Parameters["@o0"].Value);
        using var reordered = query.Reorder().CreateCommand(db);
        Assert.Empty(reordered.Parameters.Cast<System.Data.Common.DbParameter>());
        query.OrderByRaw("?", true).Reorder("email");
        using var replaced = query.CreateCommand(db);
        Assert.Empty(replaced.Parameters.Cast<System.Data.Common.DbParameter>());
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(email); insert into users values ('a'), ('b')";
        setup.ExecuteNonQuery();
        var rows = new SqliteQueryBuilder("users").OrderByRaw("case when email = ? then 0 else 1 end", "b").Get(db);
        Assert.Equal("b", rows[0]["email"]);
    }

    [Fact]
    public void GroupsConditionCollectionsAndNegatesTheWholeGroup()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var conditions = new ValueComparison[] { new("foo", 1), new("bar", "<", 2) };
        var query = new SqliteQueryBuilder("users").WhereNot(conditions);
        Assert.Equal("select * from \"users\" where not (\"foo\" = @p0 and \"bar\" < @p1)", query.ToSql());
        using var command = query.CreateCommand(db);
        Assert.Equal(1, command.Parameters["@p0"].Value);
        Assert.Equal(2, command.Parameters["@p1"].Value);
        var dictionary = new Dictionary<string, object?> { ["foo"] = 1, ["bar"] = 2 };
        Assert.Equal("select * from \"users\" where not (\"foo\" = @p0 and \"bar\" = @p1)",
            new SqliteQueryBuilder("users").WhereNot(dictionary).ToSql());
        Assert.Equal("select * from \"users\" where (\"foo\" = @p0 or \"bar\" < @p1)",
            new SqliteQueryBuilder("users").OrWhere(conditions).ToSql());
        Assert.Equal("select * from \"users\"", new SqliteQueryBuilder("users").Where(Array.Empty<ValueComparison>()).ToSql());
    }

    [Fact]
    public void NegatesNestedWhereGroups()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereNot(group => group.Where("email", "foo"));
        Assert.Equal("select * from \"users\" where not (\"email\" = @p0)", query.ToSql());
        query = new SqliteQueryBuilder("users").Where("name", "bar").WhereNot(group => group.Where("email", "foo"));
        Assert.Equal("select * from \"users\" where \"name\" = @p0 and not (\"email\" = @p1)", query.ToSql());
        query = new SqliteQueryBuilder("users").Where("name", "bar").OrWhereNot(group => group.Where("email", "foo"));
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"name\" = @p0 or not (\"email\" = @p1)", command.CommandText);
        Assert.Equal("bar", command.Parameters["@p0"].Value);
        Assert.Equal("foo", command.Parameters["@p1"].Value);
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(name, email); insert into users values ('bar','foo'), ('baz','foo'), ('baz','other')";
        setup.ExecuteNonQuery();
        Assert.Equal(2L, query.Count(db));
        Assert.Equal(1L, new SqliteQueryBuilder("users")
            .WhereNot(group => group.Where("name", "bar").OrWhere("email", "foo")).Count(db));
    }

    [Fact]
    public void GroupsNestedWhereConditionsWithBindings()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").Where("email", "foo")
            .OrWhere(group => group.Where("name", "bar").Where("age", 25));
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"email\" = @p0 or (\"name\" = @p1 and \"age\" = @p2)", command.CommandText);
        Assert.Equal("foo", command.Parameters["@p0"].Value);
        Assert.Equal("bar", command.Parameters["@p1"].Value);
        Assert.Equal(25, command.Parameters["@p2"].Value);
        query.Where(group => group.Having("ignored", 1));
        Assert.Equal(command.CommandText, query.ToSql());
        query.Where(group => group.Where(inner => inner.Where("active", true)));
        Assert.EndsWith(" and ((\"active\" = @p3))", query.ToSql());
    }

    [Fact]
    public void ExecutesNestedWherePrecedence()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(name, age); insert into users values ('a',20), ('b',30), ('c',40)";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").Where("age", ">", 20)
            .Where(group => group.Where("name", "a").OrWhereRaw("name = ?", "b"));
        Assert.Equal(1L, query.Count(db));
        Assert.Equal(1, query.Delete(db));
    }

    [Fact]
    public void CompilesRawWhereBindings()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereRaw("id = ? or email = ?", 1, "foo");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where id = @p0 or email = @p1", command.CommandText);
        Assert.Equal(1, command.Parameters["@p0"].Value);
        Assert.Equal("foo", command.Parameters["@p1"].Value);
        Assert.EndsWith(" or active = @p2", query.OrWhereRaw("active = ?", true).ToSql());
    }

    [Fact]
    public void KeepsRawClauseBindingsIndependentOfCallOrder()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(team, active); insert into users values ('aa',1), ('ab',1), ('ba',0)";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").HavingRaw("count(*) > ?", 1)
            .GroupByRaw("substr(team, 1, ?)", 1).WhereRaw("active = ?", 1);
        Assert.Equal(1L, query.Count(db));
        using var command = query.CreateCommand(db);
        Assert.Equal(3, command.Parameters.Count);
        Assert.Equal("@p0", command.Parameters[0].ParameterName);
        Assert.Equal("@g0", command.Parameters[1].ParameterName);
        Assert.Equal("@h0", command.Parameters[2].ParameterName);
        Assert.Equal(2, new SqliteQueryBuilder("users").WhereRaw("active = ?", 1).Delete(db));
    }

    [Fact]
    public void GroupsByBoundRawExpressions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var upstream = new SqliteQueryBuilder("users").GroupByRaw("DATE(created_at), ? DESC", "foo");
        using var command = upstream.CreateCommand(db);
        Assert.Equal("select * from \"users\" group by DATE(created_at), @g0 DESC", command.CommandText);
        Assert.Equal("foo", command.Parameters["@g0"].Value);
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(team); insert into users values ('aa'), ('ab'), ('ba')";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").HavingRaw("count(*) > ?", 1)
            .GroupByRaw("substr(team, 1, ?)", 1);
        Assert.Equal(1L, query.Count(db));
        using var bound = query.CreateCommand(db);
        Assert.Equal(1, bound.Parameters["@g0"].Value);
        Assert.Equal(1, bound.Parameters["@h0"].Value);
    }

    [Fact]
    public void BindsRawHavingValuesAcrossNestedGroups()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(team); insert into users values ('a'), ('a'), ('b')";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").Select("team").GroupBy("team")
            .Having(group => group.HavingRaw("count(*) > ? and '?' = '?' /* ? */", 1))
            .OrHavingRaw("team = ?", "b");
        Assert.Equal(2L, query.Count(db));
        using var command = query.CreateCommand(db);
        Assert.Equal(2, command.Parameters.Count);
        Assert.Equal(1, command.Parameters["@h0"].Value);
        Assert.Equal("b", command.Parameters["@h1"].Value);
        var before = query.ToSql();
        Assert.Throws<ArgumentException>(() => query.HavingRaw("team = ? and team = ?", "a"));
        Assert.Equal(before, query.ToSql());
    }

    [Fact]
    public void CompilesRawHavingComparisons()
    {
        Assert.Equal("select * from \"users\" having user_foo < user_bar",
            new SqliteQueryBuilder("users").HavingRaw("user_foo < user_bar").ToSql());
        Assert.Equal("select * from \"users\" having \"baz\" = @h0 or user_foo < user_bar",
            new SqliteQueryBuilder("users").Having("baz", 1).OrHavingRaw("user_foo < user_bar").ToSql());
        Assert.Equal("select * from \"users\" having \"last_login_date\" between @h0 and @h1 or user_foo < user_bar",
            new SqliteQueryBuilder("users").HavingBetween("last_login_date", "2018-11-16", "2018-12-16")
                .OrHavingRaw("user_foo < user_bar").ToSql());
    }

    [Fact]
    public void ExecutesRawAggregateHaving()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(team); insert into users values ('a'), ('a'), ('b')";
        setup.ExecuteNonQuery();
        Assert.Equal(1L, new SqliteQueryBuilder("users").Select("team").GroupBy("team")
            .HavingRaw("count(*) > 1").Count(db));
    }

    [Fact]
    public void ExcludesInclusiveHavingRanges()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id); insert into users values (1), (2), (3), (4), (5)";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").GroupBy("id").HavingNotBetween("id", 2, 4);
        Assert.Equal("select * from \"users\" group by \"id\" having \"id\" not between @h0 and @h1", query.ToSql());
        Assert.Equal(2L, query.Count(db));
        query.OrHavingNotBetween("id", 1, 3);
        Assert.Equal(3L, query.Count(db));
    }

    [Fact]
    public void CombinesAlternativeHavingRanges()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id); insert into users values (1), (2), (3), (4), (5)";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").GroupBy("id")
            .OrHavingBetween("id", 1, 2, 3).OrHavingBetween("id", 4, 5);
        Assert.Equal("select * from \"users\" group by \"id\" having \"id\" between @h0 and @h1 or \"id\" between @h2 and @h3", query.ToSql());
        Assert.Equal(4L, query.Count(db));
    }

    [Fact]
    public void HavingBetweenBindsOnlyTheFirstTwoFlattenedValues()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id); insert into users values (1), (2), (2), (3)";
        setup.ExecuteNonQuery();
        foreach (var bounds in new object?[][] { [1, 2, 3], [new[] { 1, 2 }, new[] { 3, 4 }] })
        {
            var query = new SqliteQueryBuilder("users").HavingBetween("id", bounds);
            Assert.Equal("select * from \"users\" having \"id\" between @h0 and @h1", query.ToSql());
            using var command = query.CreateCommand(db);
            Assert.Equal(2, command.Parameters.Count);
            Assert.Equal(1, command.Parameters[0].Value);
            Assert.Equal(2, command.Parameters[1].Value);
            Assert.Equal(2L, query.GroupBy("id").Count(db));
        }
    }

    [Fact]
    public void FiltersGroupsByAliasWithBoundHavingComparisons()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(email); insert into users values ('a'), ('b'), ('b'), ('c')";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").Select("email as label").GroupBy("email")
            .OrHaving("label", "b").OrHaving("label", "=", "c").OrderBy("label");
        Assert.Equal("select \"email\" as \"label\" from \"users\" group by \"email\" having \"label\" = @h0 or \"label\" = @h1 order by \"label\" asc", query.ToSql());
        Assert.Equal(2L, query.Count(db));
        Assert.Equal(1L, new SqliteQueryBuilder("users").GroupBy("email").Having("email", ">", "a").Having("email", "b").Count(db));
    }

    [Fact]
    public void AppliesGroupingBeforeOrderingAndPagination()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(team, role); insert into users values ('a','x'), ('a','x'), ('a','y'), ('b','x')";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users").Select("team", "role").OrderBy("team").OrderBy("role")
            .ForPage(2, 1).GroupBy("team").GroupBy("role");
        using var command = users.CreateCommand(db);
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal("a", reader.GetString(0));
        Assert.Equal("y", reader.GetString(1));
        Assert.False(reader.Read());
    }

    [Fact]
    public void ComparesTwoColumnsWithImplicitEqualityOrExplicitOperators()
    {
        var names = new SqliteQueryBuilder("users").WhereColumn("first_name", "last_name")
            .OrWhereColumn("first_name", "middle_name");
        Assert.Equal("select * from \"users\" where \"first_name\" = \"last_name\" or \"first_name\" = \"middle_name\"", names.ToSql());
        var dates = new SqliteQueryBuilder("users").WhereColumn("updated_at", ">", "created_at");
        Assert.Equal("select * from \"users\" where \"updated_at\" > \"created_at\"", dates.ToSql());
    }

    [Fact]
    public void CombinesQualifiedColumnComparisonsBeforeOrdering()
    {
        var query = new SqliteQueryBuilder("users").OrderBy("id").OrWhereColumn("users.a", "<", "users.b")
            .WhereColumn("users.c", "!=", "users.d");
        Assert.Equal("select * from \"users\" where \"users\".\"a\" < \"users\".\"b\" and \"users\".\"c\" != \"users\".\"d\" order by \"id\" asc", query.ToSql());
        Assert.Throws<ArgumentException>(() => query.WhereColumn("a", "unknown", "b"));
    }

    [Fact]
    public void TestsEachColumnForNullWithoutBindings()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereNull("id", "expires_at");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"id\" is null and \"expires_at\" is null", command.CommandText);
        Assert.Empty(command.Parameters);
        var present = new SqliteQueryBuilder("users").WhereNotNull("id", "expires_at");
        Assert.Equal("select * from \"users\" where \"id\" is not null and \"expires_at\" is not null", present.ToSql());
    }

    [Fact]
    public void AppendsEachAlternativeNullConditionWithOr()
    {
        var query = new SqliteQueryBuilder("users").WhereColumn("id", "owner_id")
            .OrWhereNull("a", "b").OrWhereNotNull("c", "d");
        Assert.Equal("select * from \"users\" where \"id\" = \"owner_id\" or \"a\" is null or \"b\" is null or \"c\" is not null or \"d\" is not null", query.ToSql());
    }

    [Fact]
    public void BindsValuesInPredicateOrderAndExecutesTheQuery()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id, name); insert into users values (1, 'Alice'), (2, 'O''Neil'), (3, null)";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users").Select("id").Where("id", "=", 1).OrWhere("name", "O'Neil").OrderBy("id");
        using var command = users.CreateCommand(db);
        Assert.Equal("select \"id\" from \"users\" where \"id\" = @p0 or \"name\" = @p1 order by \"id\" asc", command.CommandText);
        Assert.Equal(1, command.Parameters["@p0"].Value);
        Assert.Equal("O'Neil", command.Parameters["@p1"].Value);
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal(1, reader.GetInt32(0));
        Assert.True(reader.Read());
        Assert.Equal(2, reader.GetInt32(0));
        Assert.False(reader.Read());
    }

    [Fact]
    public void ConvertsNullEqualityAndInequalityToNullChecks()
    {
        var query = new SqliteQueryBuilder("users").Where("a", null).OrWhere("b", "<>", null);
        Assert.Throws<ArgumentException>(() => query.Where("c", ">", null));
        Assert.Equal("select * from \"users\" where \"a\" is null or \"b\" is not null", query.ToSql());
    }

    [Fact]
    public void BindsBothRangeEndpointsInOrder()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereBetween("id", 1, 2);
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"id\" between @p0 and @p1", command.CommandText);
        Assert.Equal(1, command.Parameters["@p0"].Value);
        Assert.Equal(2, command.Parameters["@p1"].Value);
        Assert.Equal("select * from \"users\" where \"id\" not between @p0 and @p1",
            new SqliteQueryBuilder("users").WhereNotBetween("id", 1, 2).ToSql());
    }

    [Theory]
    [InlineData(false, "between", 4)]
    [InlineData(true, "not between", 2)]
    public void CombinesAnAlternativeRangeWithAnExistingBinding(bool negate, string operation, int expectedCount)
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id); insert into users values (1), (2), (3), (4), (5)";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").Where("id", 1);
        if (negate) query.OrWhereNotBetween("id", 3, 5);
        else query.OrWhereBetween("id", 3, 5);
        using var command = query.CreateCommand(db);
        Assert.Equal($"select * from \"users\" where \"id\" = @p0 or \"id\" {operation} @p1 and @p2", command.CommandText);
        using var rows = command.ExecuteReader();
        var count = 0;
        while (rows.Read()) count++;
        Assert.Equal(expectedCount, count);
    }

    [Fact]
    public void UsesQualifiedOrUnqualifiedColumnsAsRangeBounds()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereBetweenColumns("id", "users.created_at", "users.updated_at");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"id\" between \"users\".\"created_at\" and \"users\".\"updated_at\"", command.CommandText);
        Assert.Empty(command.Parameters);
        var outside = new SqliteQueryBuilder("users").WhereNotBetweenColumns("id", "created_at", "updated_at");
        Assert.Equal("select * from \"users\" where \"id\" not between \"created_at\" and \"updated_at\"", outside.ToSql());
    }

    [Theory]
    [InlineData(false, "between")]
    [InlineData(true, "not between")]
    public void AppendsAlternativeColumnRangeWithoutChangingExistingBindings(bool negate, string operation)
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").Where("id", 2);
        if (negate) query.OrWhereNotBetweenColumns("id", "users.created_at", "users.updated_at");
        else query.OrWhereBetweenColumns("id", "users.created_at", "users.updated_at");
        using var command = query.CreateCommand(db);
        Assert.Equal($"select * from \"users\" where \"id\" = @p0 or \"id\" {operation} \"users\".\"created_at\" and \"users\".\"updated_at\"", command.CommandText);
        Assert.Single(command.Parameters);
        Assert.Equal(2, command.Parameters["@p0"].Value);
    }

    [Fact]
    public void ChecksABoundTimestampAgainstTwoColumns()
    {
        const string timestamp = "2020-01-01 19:30:00";
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereValueBetween(timestamp, "created_at", "updated_at");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where @p0 between \"created_at\" and \"updated_at\"", command.CommandText);
        Assert.Equal(timestamp, command.Parameters["@p0"].Value);
        var outside = new SqliteQueryBuilder("users").WhereValueNotBetween(timestamp, "created_at", "updated_at");
        Assert.Equal("select * from \"users\" where @p0 not between \"created_at\" and \"updated_at\"", outside.ToSql());
    }

    [Theory]
    [InlineData(false, "between")]
    [InlineData(true, "not between")]
    public void AppendsAlternativeValueRangesAfterExistingBindings(bool negate, string comparison)
    {
        const string timestamp = "2020-01-01 19:30:00";
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").Where("id", 2);
        if (negate) query.OrWhereValueNotBetween(timestamp, "created_at", "updated_at");
        else query.OrWhereValueBetween(timestamp, "created_at", "updated_at");
        using var command = query.CreateCommand(db);
        Assert.Equal($"select * from \"users\" where \"id\" = @p0 or @p1 {comparison} \"created_at\" and \"updated_at\"", command.CommandText);
        Assert.Equal(2, command.Parameters["@p0"].Value);
        Assert.Equal(timestamp, command.Parameters["@p1"].Value);
    }

    [Fact]
    public void BindsMembershipValuesInTheirOriginalOrder()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereIn("id", new[] { 1, 2, 3 })
            .OrWhereNotIn("id", new[] { 4, 5 });
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"id\" in (@p0, @p1, @p2) or \"id\" not in (@p3, @p4)", command.CommandText);
        Assert.Equal(new object[] { 1, 2, 3, 4, 5 }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
    }

    [Fact]
    public void EmptyMembershipListsCompileToConstantsWithoutAddingBindings()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").Where("id", 1)
            .OrWhereIn("id", Array.Empty<int>()).WhereNotIn("id", Array.Empty<int>());
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"id\" = @p0 or 0 = 1 and 1 = 1", command.CommandText);
        Assert.Single(command.Parameters);
    }

    [Fact]
    public void RejectsNestedMembershipListsBeforeAddingBindings()
    {
        var query = new SqliteQueryBuilder("users");
        Assert.Throws<ArgumentException>(() => query.WhereIn("id", new object[] { 1, new[] { 2, 3 } }));
        Assert.Equal("select * from \"users\" where \"id\" = @p0", query.Where("id", 7).ToSql());
    }

    [Fact]
    public void ConvertsLikeWildcardsForCaseSensitiveSqliteMatching()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(description); insert into users values ('Hell* World?!'), ('hell* World?!'), ('Hello World?!')";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").WhereLike("description", "Hell* _orld?%", true);
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"description\" glob @p0", command.CommandText);
        Assert.Equal("Hell[*] ?orld[?]*", command.Parameters["@p0"].Value);
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal("Hell* World?!", reader.GetString(0));
        Assert.False(reader.Read());
    }

    [Fact]
    public void CombinesLikeAndGlobWithNegationAndAlternatives()
    {
        var query = new SqliteQueryBuilder("users").WhereLike("name", "John%").OrWhereLike("name", "Jane%", true)
            .WhereNotLike("name", "%Doe%", true).OrWhereNotLike("name", "%Smith%");
        using var db = new SqliteConnection("Data Source=:memory:");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"name\" like @p0 or \"name\" glob @p1 and \"name\" not glob @p2 or \"name\" not like @p3", command.CommandText);
        Assert.Equal(new[] { "John%", "Jane*", "*Doe*", "%Smith%" }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
    }

    [Fact]
    public void CompilesNullSafeEqualityThroughBothEntryPoints()
    {
        var query = new SqliteQueryBuilder("users").WhereNullSafeEquals("foo", "bar")
            .OrWhere("baz", "<=>", "qux").Where("deleted_at", "<=>", null);
        using var db = new SqliteConnection("Data Source=:memory:");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"foo\" is @p0 or \"baz\" is @p1 and \"deleted_at\" is null", command.CommandText);
        Assert.Equal(new[] { "bar", "qux" }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
    }

    [Fact]
    public void MatchesANullParameterAgainstANullColumn()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id, name); insert into users values (1, 'Jane'), (2, null)";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").Select("id").Where("id", 3).OrWhereNullSafeEquals("name", null);
        using var command = query.CreateCommand(db);
        Assert.Equal(DBNull.Value, command.Parameters["@p1"].Value);
        using var rows = command.ExecuteReader();
        Assert.True(rows.Read());
        Assert.Equal(2, rows.GetInt32(0));
        Assert.False(rows.Read());
    }

    [Fact]
    public void NegatesEachComparisonAndKeepsBindingOrder()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereNot("name", "foo").WhereNot("name", "<>", "bar");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where not \"name\" = @p0 and not \"name\" <> @p1", command.CommandText);
        Assert.Equal(new[] { "foo", "bar" }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
    }

    [Fact]
    public void KeepsNegationOnFirstAndSubsequentOrConditions()
    {
        var query = new SqliteQueryBuilder("users").OrWhereNot("deleted_at", null).OrWhereNot("id", "<", 5);
        Assert.Equal("select * from \"users\" where not \"deleted_at\" is null or not \"id\" < @p0", query.ToSql());
    }

    [Fact]
    public void ComparesOnlyTheDatePortionOfASqliteTimestamp()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(created_at); insert into users values ('2015-12-21 23:59:59'), ('2015-12-22 00:00:00')";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").WhereDate("created_at", "=", "2015-12-21");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where strftime('%Y-%m-%d', \"created_at\") = cast(@p0 as text)", command.CommandText);
        Assert.Equal("2015-12-21", command.Parameters["@p0"].Value);
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal("2015-12-21 23:59:59", reader.GetString(0));
        Assert.False(reader.Read());
    }

    [Fact]
    public void BindsTypedDatesUsingTheirCalendarDate()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereDate("created_at", new DateOnly(2025, 1, 2))
            .OrWhereDate("updated_at", ">", new DateTimeOffset(2025, 1, 3, 23, 45, 0, TimeSpan.FromHours(-5)));
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where strftime('%Y-%m-%d', \"created_at\") = cast(@p0 as text) or strftime('%Y-%m-%d', \"updated_at\") > cast(@p1 as text)", command.CommandText);
        Assert.Equal(new[] { "2025-01-02", "2025-01-03" }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
    }

    [Fact]
    public void CompilesTimeComparisonsAndPreservesStringBindings()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereTime("created_at", ">=", "22:00").OrWhereTime("created_at", "22:00");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where strftime('%H:%M:%S', \"created_at\") >= cast(@p0 as text) or strftime('%H:%M:%S', \"created_at\") = cast(@p1 as text)", command.CommandText);
        Assert.Equal(new[] { "22:00", "22:00" }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
    }

    [Fact]
    public void MatchesClockTimeAcrossCalendarDays()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(created_at); insert into users values ('2025-01-01 22:00:00'), ('2025-01-02 22:00:00'), ('2025-01-03 22:00:01')";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").WhereTime("created_at", new TimeOnly(22, 0));
        using var command = query.CreateCommand(db);
        using var rows = command.ExecuteReader();
        Assert.True(rows.Read());
        Assert.True(rows.Read());
        Assert.False(rows.Read());
    }

    [Fact]
    public void ComparesDayMonthAndYearAsFormattedBySqlite()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(created_at); insert into users values ('2014-05-01 23:59:59'), ('2014-05-02'), ('2014-06-01'), ('2015-05-01')";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").WhereDay("created_at", "=", 1)
            .WhereMonth("created_at", "=", 5).WhereYear("created_at", "=", 2014);
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where strftime('%d', \"created_at\") = cast(@p0 as text) and strftime('%m', \"created_at\") = cast(@p1 as text) and strftime('%Y', \"created_at\") = cast(@p2 as text)", command.CommandText);
        Assert.Equal(new object[] { "01", "05", 2014 }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
        using var rows = command.ExecuteReader();
        Assert.True(rows.Read());
        Assert.Equal("2014-05-01 23:59:59", rows.GetString(0));
        Assert.False(rows.Read());
    }

    [Fact]
    public void ExtractsCalendarPartsFromTypedDatesForAlternativeConditions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var date = new DateOnly(2025, 2, 3);
        var query = new SqliteQueryBuilder("users").OrWhereDay("d", date).OrWhereMonth("d", date).OrWhereYear("d", date);
        using var command = query.CreateCommand(db);
        Assert.Equal(new[] { "03", "02", "2025" }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
        Assert.Contains(" or strftime('%m'", command.CommandText);
        Assert.Contains(" or strftime('%Y'", command.CommandText);
    }

    [Fact]
    public void OrdersByLatestTimestamp()
    {
        var users = new SqliteQueryBuilder("users").Latest();
        Assert.Equal("select * from \"users\" order by \"created_at\" desc", users.ToSql());
        Assert.Equal("select * from \"users\" order by \"created_at\" desc limit 1", users.Limit(1).ToSql());
        Assert.Equal("select * from \"users\" order by \"updated_at\" desc", new SqliteQueryBuilder("users").Latest("updated_at").ToSql());
    }

    [Fact]
    public void OrdersByOldestTimestamp()
    {
        var users = new SqliteQueryBuilder("users").Oldest();
        Assert.Equal("select * from \"users\" order by \"created_at\" asc", users.ToSql());
        Assert.Equal("select * from \"users\" order by \"created_at\" asc limit 1", users.Limit(1).ToSql());
        Assert.Equal("select * from \"users\" order by \"updated_at\" asc", new SqliteQueryBuilder("users").Oldest("updated_at").ToSql());
    }

    [Fact]
    public void PagesBeforeAndAfterNullOrZeroIds()
    {
        Assert.Equal("select * from \"users\" where \"id\" is not null order by \"id\" desc limit 15",
            new SqliteQueryBuilder("users").ForPageBeforeId(15, null).ToSql());
        Assert.Equal("select * from \"users\" where \"id\" < @p0 order by \"id\" desc limit 15",
            new SqliteQueryBuilder("users").ForPageBeforeId(15, 0).ToSql());
        Assert.Equal("select * from \"users\" where \"id\" is not null order by \"id\" asc limit 15",
            new SqliteQueryBuilder("users").ForPageAfterId(15, null).ToSql());
        Assert.Equal("select * from \"users\" where \"id\" > @p0 order by \"id\" asc limit 15",
            new SqliteQueryBuilder("users").ForPageAfterId().ToSql());
    }

    [Fact]
    public void ReplacesOnlyThePageColumnOrderingAndBindsTheCursor()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").OrderByDesc("sequence").OrderBy("team")
            .ForPageAfterId(3, 17, "sequence");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"sequence\" > @p0 order by \"team\" asc, \"sequence\" asc limit 3", command.CommandText);
        Assert.Equal(17L, command.Parameters["@p0"].Value);
    }

    [Fact]
    public void ChecksExistenceWithTheCurrentFiltersAndPagination()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id); insert into users values (1), (2)";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users");
        Assert.True(users.Exists(db));
        var query = users.Where("id", 2);
        var originalSql = query.ToSql();
        Assert.False(query.DoesntExist(db));
        Assert.Equal(originalSql, query.ToSql());
        Assert.False(query.Offset(1).Exists(db));
        Assert.True(query.DoesntExist(db));
    }

    [Fact]
    public void ChecksExistenceInTheSuppliedTransaction()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id)";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users");
        using var transaction = db.BeginTransaction();
        setup.Transaction = transaction;
        setup.CommandText = "insert into users values (1)";
        setup.ExecuteNonQuery();
        Assert.True(users.Exists(db, transaction));
        transaction.Rollback();
        Assert.True(users.DoesntExist(db));
    }

    [Fact]
    public void ExistenceCallbacksReturnTrueOrTheFallbackResult()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id)";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users");
        Assert.Equal(123, users.ExistsOr(db, () => 123));
        Assert.Equal(true, users.DoesntExistOr(db, () => throw new InvalidOperationException()));

        setup.CommandText = "insert into users values (1)";
        setup.ExecuteNonQuery();
        Assert.Equal(123, users.DoesntExistOr(db, () => 123));
        Assert.Equal(true, users.ExistsOr(db, () => throw new InvalidOperationException()));
    }

    [Fact]
    public void CountsRowsAndColumnsWithoutReplacingTheSelectedColumns()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id, name); insert into users values (1,'foo'), (2,'foo'), (3,null), (4,'bar')";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users").Select("name").Where("id", "<", 4).OrderBy("id");
        Assert.Equal(3L, users.Count(db));
        Assert.Equal(2L, users.Count(db, "name"));
        Assert.Equal(1L, users.Distinct().Count(db, "name"));
        Assert.Equal(3L, users.Count(db));
        using var select = users.CreateCommand(db);
        Assert.Equal("select distinct \"name\" from \"users\" where \"id\" < @p0 order by \"id\" asc", select.CommandText);
        Assert.Equal("foo", select.ExecuteScalar());
    }

    [Fact]
    public void ExecutesAggregatesAndThenTheOriginalSelect()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id, name); insert into users values (2,'foo'), (4,'bar'), (4,'baz')";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users").Select("name").Where("id", 2);
        Assert.Equal(1L, users.Count(db));
        Assert.Equal(2L, users.Sum(db, "id"));
        using var command = users.CreateCommand(db);
        Assert.Equal("foo", command.ExecuteScalar());

        var distinct = new SqliteQueryBuilder("users").Distinct();
        Assert.Equal(3d, distinct.Average(db, "id"));
        Assert.Equal(6L, distinct.Sum(db, "id"));
        Assert.Equal("bar", distinct.Min(db, "name"));
        Assert.Equal("foo", distinct.Max(db, "name"));
        distinct.Where("id", 0);
        Assert.Equal(0L, distinct.Sum(db, "id"));
        Assert.Null(distinct.Average(db, "id"));
        Assert.Null(distinct.Min(db, "name"));
        Assert.Null(distinct.Max(db, "name"));
    }

    [Fact]
    public void GetsRowsWithTemporaryColumnsAndPreservesTheOriginalSelect()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(foo, bar, baz); insert into users values (1, null, 'first'), (2, 'x', 'second')";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users").OrderBy("foo");
        Assert.Equal(new[] { "foo", "bar", "baz" }, users.Get(db)[0].Keys);
        var rows = users.Get(db, ["foo", "bar"]);
        Assert.Equal(new[] { "foo", "bar" }, rows[0].Keys);
        Assert.Null(rows[0]["bar"]);
        Assert.Equal("x", rows[1]["bar"]);
        Assert.Equal("first", users.Get(db, ["baz"])[0]["baz"]);
        Assert.Equal("select * from \"users\" order by \"foo\" asc", users.ToSql());
        Assert.Equal("second", Assert.Single(users.Select("baz as label").Where("foo", 2).Get(db, ["foo"]))["label"]);
        Assert.Empty(users.Where("foo", 3).Get(db));
    }

    [Fact]
    public void RetrievesTheFirstMatchingRowOrFindsOneById()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id, foo); insert into users values (1,'bar'), (2,'baz')";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users");
        Assert.Equal("bar", users.Find(db, 1, ["foo"])!["foo"]);
        Assert.Equal("select * from \"users\" where \"id\" = @p0 limit 1", users.ToSql());
        Assert.Equal("baz", new SqliteQueryBuilder("users").OrderByDesc("id").First(db)!["foo"]);
        Assert.Equal("bar", users.FirstOrFail(db)["foo"]);
        var missing = new SqliteQueryBuilder("users");
        Assert.Null(missing.Find(db, 3));
        Assert.Null(missing.First(db));
        var error = Assert.Throws<RecordNotFoundException>(() => missing.FirstOrFail(db));
        Assert.Equal("No record found for the given query.", error.Message);
    }

    [Fact]
    public void FindOrReturnsTheRequestedColumnsOrCallsTheFallback()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id, name); insert into users values (1, 'Jane')";
        setup.ExecuteNonQuery();
        static object UnexpectedFallback() => throw new InvalidOperationException();
        var all = new SqliteQueryBuilder("users").FindOr(db, 1, UnexpectedFallback);
        Assert.Equal(new[] { "id", "name" }, Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(all).Keys);
        var projected = new SqliteQueryBuilder("users").FindOr(db, 1, UnexpectedFallback, ["name"]);
        var entry = Assert.Single(Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(projected));
        Assert.Equal("name", entry.Key);
        Assert.Equal("Jane", entry.Value);
        Assert.Equal("callback result", new SqliteQueryBuilder("users").FindOr(db, 2, () => "callback result"));
    }

    [Fact]
    public void SoleReturnsOneProjectedRowAndDistinguishesMissingAndMultipleMatches()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table posts(id, title); insert into posts values (1, 'Foo Post'), (2, 'Bar Post'), (3, 'Other Post')";
        setup.ExecuteNonQuery();
        var foo = new SqliteQueryBuilder("posts").Where("title", "Foo Post");
        Assert.Equal(1L, Assert.Single(foo.Sole(db, ["id"])).Value);
        var row = foo.Select("id", "title").Sole(db);
        Assert.Equal(new[] { "id", "title" }, row.Keys);
        Assert.Equal("Foo Post", row["title"]);
        Assert.Throws<RecordsNotFoundException>(() => new SqliteQueryBuilder("posts").Where("title", "Baz Post").Sole(db));
        var error = Assert.Throws<MultipleRecordsFoundException>(() => new SqliteQueryBuilder("posts").Limit(1).Sole(db));
        Assert.Equal(2, error.Count);
        Assert.Equal("2 records were found.", error.Message);
    }

    [Fact]
    public void RetrievesTheFirstOrOnlyScalarValue()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id, foo); insert into users values (1, 'bar'), (2, null)";
        setup.ExecuteNonQuery();
        var user = new SqliteQueryBuilder("users").Where("id", 1);
        Assert.Equal("bar", user.Value(db, "foo"));
        Assert.Equal("bar", user.SoleValue(db, "foo as label"));
        Assert.Equal(1L, user.Select("id", "foo").Value(db, "foo"));
        var missing = new SqliteQueryBuilder("users").Where("id", 3);
        Assert.Null(missing.Value(db, "foo"));
        Assert.Throws<RecordsNotFoundException>(() => missing.SoleValue(db, "foo"));
        Assert.Throws<MultipleRecordsFoundException>(() => new SqliteQueryBuilder("users").SoleValue(db, "foo"));
        Assert.Null(new SqliteQueryBuilder("users").Where("id", 2).SoleValue(db, "foo"));
    }

    [Fact]
    public void InsertsBoundValuesWithoutUsingSelectBindings()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id integer primary key, email, nickname)";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users").Where("id", 1);
        Assert.True(users.Insert(db, new Dictionary<string, object?> { ["email"] = "O'Neil", ["nickname"] = null }));
        Assert.True(users.Insert(db, new Dictionary<string, object?>()));
        var row = users.Sole(db);
        Assert.Equal("O'Neil", row["email"]);
        Assert.Null(row["nickname"]);
        using var tx = db.BeginTransaction();
        Assert.True(users.Insert(db, new Dictionary<string, object?> { ["email"] = "second" }, tx));
        Assert.Equal(2L, new SqliteQueryBuilder("users").Count(db, transaction: tx));
        tx.Rollback();
        Assert.Equal(1L, new SqliteQueryBuilder("users").Count(db));
    }

    [Fact]
    public void BatchInsertsMatchColumnsByNameAndExecuteAsOneStatement()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id integer primary key, name)";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users");
        var first = new Dictionary<string, object?> { ["id"] = 1, ["name"] = "one" };
        var second = new Dictionary<string, object?> { ["name"] = "two", ["id"] = 2 };
        Assert.True(users.Insert(db, Array.Empty<Dictionary<string, object?>>()));
        Assert.Throws<SqliteException>(() => users.Insert(db, new[] { first, first }));
        Assert.True(users.DoesntExist(db));
        Assert.Throws<ArgumentException>(() => users.Insert(db, new[] { first, new Dictionary<string, object?> { ["id"] = 2, ["other"] = "bad" } }));
        Assert.True(users.DoesntExist(db));
        Assert.True(users.Insert(db, new[] { first, second }));
        Assert.Equal(new[] { "one", "two" }, users.OrderBy("id").Get(db).Select(row => row["name"]));
    }

    [Fact]
    public void InsertOrIgnoreCountsInsertedRowsAndSkipsConflicts()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(email text unique not null)";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users");
        var foo = new Dictionary<string, object?> { ["email"] = "foo" };
        var bar = new Dictionary<string, object?> { ["email"] = "bar" };
        Assert.Equal(1, users.InsertOrIgnore(db, foo));
        Assert.Equal(0, users.InsertOrIgnore(db, foo));
        Assert.Equal(1, users.InsertOrIgnore(db, new[] { foo, bar, bar }));
        Assert.Equal(0, users.InsertOrIgnore(db, Array.Empty<Dictionary<string, object?>>()));
        Assert.Equal(0, users.InsertOrIgnore(db, new Dictionary<string, object?>()));
        Assert.Equal(2L, users.Count(db));
    }

    [Fact]
    public void InsertsSelectedRowsWithSourceBindingsAndOptionalTargetColumns()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table table1(foo unique); create table table2(bar, foreign_id); insert into table2 values ('a', 5), ('b', 6), ('c', 7)";
        setup.ExecuteNonQuery();
        var target = new SqliteQueryBuilder("table1").Where("foo", "unused");
        var source = new SqliteQueryBuilder("table2").Select("bar").Where("foreign_id", 5);
        Assert.Equal(1, target.InsertUsing(db, ["foo"], source));
        Assert.Equal(0, target.InsertOrIgnoreUsing(db, ["foo"], source));
        var others = new SqliteQueryBuilder("table2").Select("bar").Where("foreign_id", ">", 5);
        Assert.Equal(2, target.InsertUsing(db, [], others));
        Assert.Equal(0, target.InsertOrIgnoreUsing(db, ["*"], others));
        Assert.Equal(new object?[] { "a", "b", "c" }, new SqliteQueryBuilder("table1").OrderBy("foo").Get(db).Select(row => row["foo"]));
    }

    [Fact]
    public void InsertGetIdReturnsTheInsertedKeyIncludingForDefaultValues()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id integer primary key, email text default 'default')";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users");
        Assert.Equal(1L, users.InsertGetId(db, new Dictionary<string, object?> { ["email"] = "foo" }, "id"));
        Assert.Equal(2L, users.InsertGetId(db, new Dictionary<string, object?>()));
        Assert.Equal("default", users.Where("id", 2).Value(db, "email"));
    }

    [Fact]
    public void UpdatesMatchingRowsWithBoundValuesAndRespectsAnOrderedLimit()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id integer primary key, email, name); insert into users(id) values (1),(2),(3)";
        setup.ExecuteNonQuery();
        var target = new SqliteQueryBuilder("users").Where("id", 1);
        Assert.Equal(1, target.Update(db, new Dictionary<string, object?> { ["email"] = "foo", ["name"] = "bar" }));
        Assert.Equal("bar", target.Value(db, "name"));
        var limited = new SqliteQueryBuilder("users").Where("id", ">", 1).OrderByDesc("id").Limit(1);
        Assert.Equal(1, limited.Update(db, new Dictionary<string, object?> { ["email"] = "latest" }));
        var users = new SqliteQueryBuilder("users").OrderBy("id").Get(db, ["email"]);
        Assert.Equal(new object?[] { "foo", null, "latest" }, users.Select(row => row["email"]));
    }

    [Fact]
    public void DeletesFilteredRowsOrAnIdAndRespectsOrderedLimits()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id integer primary key, email); insert into users values (1,'one'),(2,'foo'),(3,'three'),(4,'four')";
        setup.ExecuteNonQuery();
        Assert.Equal(1, new SqliteQueryBuilder("users").Where("email", "foo").Delete(db));
        Assert.Equal(1, new SqliteQueryBuilder("users").Delete(db, 1));
        Assert.Equal(0, new SqliteQueryBuilder("users").Delete(db, 1));
        using var tx = db.BeginTransaction();
        Assert.Equal(1, new SqliteQueryBuilder("users").OrderByDesc("id").Limit(1).Delete(db, transaction: tx));
        Assert.Equal(3L, new SqliteQueryBuilder("users").SoleValue(db, "id", tx));
        tx.Rollback();
        Assert.Equal(2L, new SqliteQueryBuilder("users").Count(db));
    }

    [Fact]
    public void UpdatesCountersUsingSignedAmountsAndExtraAssignments()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table accounting(user_id, wallet_1 real, wallet_2 real); insert into accounting values (1,0,0),(2,0,0)";
        setup.ExecuteNonQuery();
        var account = new SqliteQueryBuilder("accounting").Where("user_id", 2);
        Assert.Equal(1, account.IncrementEach(db, new Dictionary<string, decimal> { ["wallet_1"] = 31.5m, ["wallet_2"] = -32.5m }));
        Assert.Equal(1, account.Decrement(db, "wallet_1"));
        var row = account.Sole(db);
        Assert.Equal(30.5d, row["wallet_1"]);
        Assert.Equal(-32.5d, row["wallet_2"]);
        Assert.Equal(1, account.Increment(db, "wallet_1", 3000, new Dictionary<string, object?> { ["wallet_1"] = 1.5 }));
        Assert.Equal(1.5d, account.Value(db, "wallet_1"));
        Assert.Equal(0d, new SqliteQueryBuilder("accounting").Where("user_id", 1).Value(db, "wallet_1"));
    }

    [Fact]
    public void UpsertsRowsByUniqueKeyAndUpdatesOnlyRequestedColumns()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(email text unique, name, note)";
        setup.ExecuteNonQuery();
        var users = new SqliteQueryBuilder("users");
        var foo = new Dictionary<string, object?> { ["email"] = "foo", ["name"] = "bar", ["note"] = "original" };
        var foo2 = new Dictionary<string, object?> { ["note"] = null, ["name"] = "bar2", ["email"] = "foo2" };
        Assert.Equal(2, users.Upsert(db, new[] { foo, foo2 }, ["email"]));
        foo["name"] = "changed";
        foo["note"] = "replacement";
        Assert.Equal(1, users.Upsert(db, new[] { foo }, ["email"], ["name"]));
        var row = new SqliteQueryBuilder("users").Where("email", "foo").Sole(db);
        Assert.Equal("changed", row["name"]);
        Assert.Equal("original", row["note"]);
        Assert.Equal(1, users.Upsert(db, new[] { foo }, ["email"]));
        Assert.Equal("replacement", new SqliteQueryBuilder("users").Where("email", "foo").Value(db, "note"));
        Assert.Throws<SqliteException>(() => users.Upsert(db, new[] { foo }, ["email"], []));
        Assert.Equal(0, users.Upsert(db, Array.Empty<Dictionary<string, object?>>(), ["email"]));
        Assert.Throws<ArgumentException>(() => users.Upsert(db, new[] { foo }, []));
    }

    [Fact]
    public void GroupsColumnComparisonsWithTheRequestedConjunction()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").WhereColumn([
            new("first_name", "last_name"), new("updated_at", ">", "created_at")]);
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" where (\"first_name\" = \"last_name\" and \"updated_at\" > \"created_at\")", command.CommandText);
        Assert.Empty(command.Parameters);
        var alternatives = new SqliteQueryBuilder("users").Where("xxxx", "xxxx")
            .OrWhereColumn([new("foo", "_foo"), new("bar", "_bar")]).WhereColumn([]);
        using var bound = alternatives.CreateCommand(db);
        Assert.Equal("select * from \"users\" where \"xxxx\" = @p0 or (\"foo\" = \"_foo\" or \"bar\" = \"_bar\")", bound.CommandText);
        Assert.Single(bound.Parameters);
    }

    [Fact]
    public void JoinsTablesUsingColumnComparisons()
    {
        var query = new SqliteQueryBuilder("users").Join("contacts", "users.id", "contacts.id")
            .LeftJoin("photos", "users.id", "=", "photos.id");
        Assert.Equal("select * from \"users\" inner join \"contacts\" on \"users\".\"id\" = \"contacts\".\"id\" left join \"photos\" on \"users\".\"id\" = \"photos\".\"id\"", query.ToSql());
        Assert.Equal("select * from \"sizes\" cross join \"colors\"", new SqliteQueryBuilder("sizes").CrossJoin("colors").ToSql());
    }

    [Fact]
    public void JoinedReadsAndWritesUseTheMatchingBaseRows()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id, name); create table photos(owner); insert into users values (1,'a'),(2,'b'); insert into photos values (2)";
        setup.ExecuteNonQuery();
        var left = new SqliteQueryBuilder("users as u").LeftJoin("photos", "u.id", "photos.owner")
            .Select("photos.owner").OrderBy("u.id").Get(db);
        Assert.Equal(new object?[] { null, 2L }, left.Select(row => row["owner"]));
        var joined = new SqliteQueryBuilder("users as u").Join("photos", "u.id", "photos.owner");
        Assert.Equal(1, joined.Update(db, new Dictionary<string, object?> { ["name"] = "changed" }));
        Assert.Equal(1, joined.Delete(db));
        Assert.Equal("a", new SqliteQueryBuilder("users").SoleValue(db, "name"));
    }

    [Fact]
    public void JoinsOnAlternativeOrAdditionalColumnMatches()
    {
        var users = new SqliteQueryBuilder("users").Join("contacts", join =>
            join.On("users.id", "=", "contacts.id").OrOn("users.name", "contacts.name"));
        Assert.Equal("select * from \"users\" inner join \"contacts\" on \"users\".\"id\" = \"contacts\".\"id\" or \"users\".\"name\" = \"contacts\".\"name\"", users.ToSql());

        var byTenant = new SqliteQueryBuilder("users").LeftJoin("contacts", join =>
            join.On("users.id", "contacts.id").On("users.tenant", "contacts.tenant"));
        Assert.Equal("select * from \"users\" left join \"contacts\" on \"users\".\"id\" = \"contacts\".\"id\" and \"users\".\"tenant\" = \"contacts\".\"tenant\"", byTenant.ToSql());
    }

    [Fact]
    public void CompilesBoundJoinConditionsConsistentlyAcrossExecutions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").Join("contacts", j =>
            j.Where("users.id", "=", "foo").OrWhere("users.name", "bar"));
        for (var i = 0; i < 2; i++)
        {
            using var command = query.CreateCommand(db);
            Assert.Equal("select * from \"users\" inner join \"contacts\" on \"users\".\"id\" = @j0_0 or \"users\".\"name\" = @j0_1", command.CommandText);
            Assert.Equal(new[] { "foo", "bar" }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
        }
    }

    [Fact]
    public void CompilesNullChecksInJoinConditions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        void Check(Action<SqliteJoinClause> configure, string expected)
        {
            var query = new SqliteQueryBuilder("users").Join("contacts", join =>
            {
                join.On("users.id", "contacts.id");
                configure(join);
            });
            using var command = query.CreateCommand(db);
            Assert.Equal("select * from \"users\" inner join \"contacts\" on \"users\".\"id\" = \"contacts\".\"id\" " + expected, command.CommandText);
            Assert.Empty(command.Parameters);
        }
        Check(j => j.WhereNull("contacts.deleted_at"), "and \"contacts\".\"deleted_at\" is null");
        Check(j => j.OrWhereNull("contacts.deleted_at"), "or \"contacts\".\"deleted_at\" is null");
        Check(j => j.WhereNotNull("contacts.deleted_at"), "and \"contacts\".\"deleted_at\" is not null");
        Check(j => j.OrWhereNotNull("contacts.deleted_at"), "or \"contacts\".\"deleted_at\" is not null");
    }

    [Fact]
    public void BindsMembershipValuesInJoinConditions()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        object?[] values = [48, "baz", null];
        void Check(Action<SqliteJoinClause> configure, string conjunction, string operation)
        {
            var query = new SqliteQueryBuilder("users").Join("contacts", j =>
            {
                j.On("users.id", "contacts.id");
                configure(j);
            });
            using var command = query.CreateCommand(db);
            Assert.Equal($"select * from \"users\" inner join \"contacts\" on \"users\".\"id\" = \"contacts\".\"id\" {conjunction} \"contacts\".\"name\" {operation} (@j0_0, @j0_1, @j0_2)", command.CommandText);
            Assert.Equal(new object[] { 48, "baz", DBNull.Value }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
        }
        Check(j => j.WhereIn("contacts.name", values), "and", "in");
        Check(j => j.OrWhereIn("contacts.name", values), "or", "in");
        Check(j => j.WhereNotIn("contacts.name", values), "and", "not in");
        Check(j => j.OrWhereNotIn("contacts.name", values), "or", "not in");
    }

    [Fact]
    public void NestsAlternativeGroupsInsideALeftJoin()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").LeftJoin("contacts", j =>
            j.On("users.id", "contacts.id").Where("contacts.is_active", 1).OrOn(group =>
                group.OrWhere(g => g.Where("contacts.country", "UK").OrOn("contacts.type", "users.type"))
                    .Where(g => g.Where("contacts.country", "US").OrWhereNull("contacts.is_partner"))));
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" left join \"contacts\" on \"users\".\"id\" = \"contacts\".\"id\" and \"contacts\".\"is_active\" = @j0_0 or ((\"contacts\".\"country\" = @j0_g0_g0_0 or \"contacts\".\"type\" = \"users\".\"type\") and (\"contacts\".\"country\" = @j0_g0_g1_0 or \"contacts\".\"is_partner\" is null))", command.CommandText);
        Assert.Equal(new object[] { 1, "UK", "US" }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
    }

    [Fact]
    public void GroupsJoinAlternativesAfterTheKeyComparison()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id); create table contacts(id, country, is_partner); insert into users values (1),(2); insert into contacts values (1,'CA',1),(3,'US',0)";
        setup.ExecuteNonQuery();
        var rows = new SqliteQueryBuilder("users").LeftJoin("contacts", j => j.On("users.id", "contacts.id")
            .Where(g => g.Where("contacts.country", "US").OrWhere("contacts.is_partner", 1)))
            .Select("contacts.country").OrderBy("users.id").Get(db);
        Assert.Equal(new object?[] { "CA", null }, rows.Select(row => row["country"]));
    }

    [Fact]
    public void CrossJoinAcceptsAColumnCondition()
    {
        var query = new SqliteQueryBuilder("tableB").CrossJoin("tableA", "tableA.column1", "=", "tableB.column2");
        Assert.Equal("select * from \"tableB\" cross join \"tableA\" on \"tableA\".\"column1\" = \"tableB\".\"column2\"", query.ToSql());
        Assert.Equal(query.ToSql(), new SqliteQueryBuilder("tableB")
            .CrossJoin("tableA", j => j.On("tableA.column1", "tableB.column2")).ToSql());
    }

    [Fact]
    public void RightJoinRetainsUnmatchedRowsFromTheJoinedTable()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(id); create table contacts(id); insert into users values (1),(2); insert into contacts values (2),(3)";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").RightJoin("contacts", "users.id", "contacts.id");
        Assert.Equal(query.ToSql(), new SqliteQueryBuilder("users").RightJoin("contacts", j => j.On("users.id", "contacts.id")).ToSql());
        var rows = query.Select("users.id as user_id", "contacts.id as contact_id").OrderBy("contacts.id").Get(db);
        Assert.Equal(new object?[] { 2L, null }, rows.Select(row => row["user_id"]));
        Assert.Equal(new object?[] { 2L, 3L }, rows.Select(row => row["contact_id"]));
    }

    [Fact]
    public void JoinWhereShortcutsBindValuesInSeparateJoinClauses()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var query = new SqliteQueryBuilder("users").LeftJoinWhere("photos", "users.id", "=", "bar")
            .JoinWhere("photos", "users.id", "=", "foo");
        using var command = query.CreateCommand(db);
        Assert.Equal("select * from \"users\" left join \"photos\" on \"users\".\"id\" = @j0_0 inner join \"photos\" on \"users\".\"id\" = @j1_0", command.CommandText);
        Assert.Equal(new[] { "bar", "foo" }, command.Parameters.Cast<SqliteParameter>().Select(p => p.Value));
        var right = new SqliteQueryBuilder("users").RightJoinWhere("contacts", "users.active", "=", 1);
        Assert.Equal(new SqliteQueryBuilder("users").RightJoin("contacts", j => j.Where("users.active", 1)).ToSql(), right.ToSql());
    }

    [Fact]
    public void SelectsDistinctRowsOnTheSuppliedConnection()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "create table users(foo, bar); insert into users values (1, 2), (1, 2)";
        setup.ExecuteNonQuery();
        var query = new SqliteQueryBuilder("users").Distinct().Select("foo", "bar");
        Assert.Equal("select distinct \"foo\", \"bar\" from \"users\"", query.ToSql());
        using var command = query.CreateCommand(db);
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal(1, reader.GetInt32(0));
        Assert.Equal(2, reader.GetInt32(1));
        Assert.False(reader.Read());
    }
}
