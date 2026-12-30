using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationExistsRuleTest / ValidationUniqueRuleTest.
public sealed class FluentDatabaseRuleTests
{
    [Fact]
    public void FormatsScalarConditionsAndIgnoredIds()
    {
        Assert.Equal("exists:table,NULL,foo,\"bar\"", new ExistsRule("table").Where("foo", "bar").ToString());
        Assert.Equal("exists:table,column,foo,\"bar\"", new ExistsRule("table", "column").Where("foo", "bar").ToString());
        Assert.Equal("unique:table,NULL,NULL,id,foo,\"bar\"", new UniqueRule("table").Where("foo", "bar").ToString());
        Assert.Equal("unique:table,column,\"Taylor, Otwell\",id_column,foo,\"bar\"", new UniqueRule("table", "column").Ignore("Taylor, Otwell", "id_column").Where("foo", "bar").ToString());
        Assert.Equal("unique:table,NULL,NULL,id,foo,\"\"\"bar\"\"\"", new UniqueRule("table").Where("foo", "\"bar\"").ToString());
        Assert.Equal("unique:table,column,\"a\\\"b\\'c\\\\d\",id", new UniqueRule("table", "column").Ignore("a\"b'c\\d").ToString());
    }

    [Theory]
    [InlineData(null, "NULL")]
    [InlineData(0, "0")]
    [InlineData(0.13, "0.13")]
    [InlineData(true, "1")]
    [InlineData(false, "0")]
    public void ScalarWhereValuesUseLaravelStringConversion(object? value, string expected)
        => Assert.Equal($"unique:table,column,NULL,id,foo,\"{expected}\"", new UniqueRule("table", "column").Where("foo", value).ToString());

    [Fact]
    public void NullInequalityAndSoftDeleteHelpersHaveTheExpectedStringForm()
    {
        Assert.Equal("unique:table,NULL,NULL,id,foo,\"!bar\"", new UniqueRule("table").WhereNot("foo", "bar").ToString());
        Assert.Equal("unique:table,NULL,NULL,id,foo,\"!0\"", new UniqueRule("table").WhereNot("foo", false).ToString());
        Assert.Equal("unique:table,NULL,NULL,id,foo,\"NOT_NULL\"", new UniqueRule("table").WhereNotNull("foo").ToString());
        Assert.Equal("exists:table,NULL,deleted_at,\"NULL\"", new ExistsRule("table").WithoutTrashed().ToString());
        Assert.Equal("unique:table,NULL,NULL,id,softdeleted_at,\"NOT_NULL\"", new UniqueRule("table").OnlyTrashed("softdeleted_at").ToString());
    }

    [Theory]
    [InlineData("in", 1, true)]
    [InlineData("in", 2, true)]
    [InlineData("in", 3, false)]
    [InlineData("in", 4, false)]
    [InlineData("not_in", 1, false)]
    [InlineData("not_in", 2, false)]
    [InlineData("not_in", 3, true)]
    [InlineData("not_in", 4, true)]
    [InlineData("combined", 1, false)]
    [InlineData("combined", 2, false)]
    [InlineData("combined", 3, true)]
    [InlineData("combined", 4, false)]
    [InlineData("combined", 5, true)]
    public void MembershipConstraintsChooseTheExpectedRows(string mode, int id, bool expected)
    {
        using var connection = Open(); var rule = new ExistsRule("users", "id");
        if (mode == "in") rule.WhereIn("type", new[] { "foo", "bar" });
        else if (mode == "not_in") rule.WhereNotIn("type", new[] { "foo", "bar" });
        else rule.WhereIn("type", new[] { "foo", "bar", "baz" }).WhereNotIn("type", new[] { "foo", "bar" });
        Assert.Equal(expected, Check(connection, rule, id));
    }

    [Fact]
    public void ArrayInputAndConditionalModifiersUseTheSameConstraints()
    {
        using var connection = Open();
        var rule = new ExistsRule("users", "id").When(true, builder => builder.WhereNotIn("type", new[] { "foo", "bar" }))
            .Unless(true, builder => builder.WhereNotIn("type", new[] { "baz", "other" }));
        Assert.False(Check(connection, rule, new[] { 1, 2 })); Assert.True(Check(connection, rule, new[] { 3, 4 }));
        Assert.Single(rule.QueryCallbacks()); Assert.Equal("exists:users,id", rule.ToString());
    }

    [Theory]
    [InlineData("NULL", 7, true)]
    [InlineData("NULL", 10, false)]
    [InlineData("NOT_NULL", 1, false)]
    [InlineData("NOT_NULL", 6, true)]
    [InlineData("!bar", 1, false)]
    [InlineData("!bar", 8, true)]
    [InlineData("x\\\",id,NOT_NULL,type,\"!", 1, false)]
    public void EqualityTreatsMarkerLookingValuesAsLiteralStrings(string literal, int id, bool expected)
    {
        using var connection = Open();
        Assert.Equal(expected, Check(connection, new ExistsRule("users", "id").Where("type", literal), id));
    }

    [Fact]
    public void DuplicateConstraintsAndGroupedCallbacksRemainConjunctive()
    {
        using var connection = Open();
        var not = new ExistsRule("users", "id").WhereNot("type", "foo").WhereNot("type", "bar");
        Assert.False(Check(connection, not, 1)); Assert.False(Check(connection, not, 2)); Assert.True(Check(connection, not, 3));
        var impossible = new ExistsRule("users", "id").Where("type", "foo").Where("type", "bar");
        Assert.False(Check(connection, impossible, 1)); Assert.False(Check(connection, impossible, 2));
        Action<SqliteQueryBuilder> callback = query => query.Where("type", "foo").OrWhere("type", "bar");
        var grouped = new ExistsRule("users", "id").Using(callback);
        Assert.Same(callback, Assert.Single(grouped.QueryCallbacks()));
        Assert.False(Check(connection, grouped, 3)); Assert.True(Check(connection, grouped, 2));
    }

    [Fact]
    public void WhereAcceptsArrayableValuesAndEnums()
    {
        using var connection = Open();
        Assert.True(Check(connection, new ExistsRule("users", "id").Where("type", new Collection(new[] { "foo", "bar" })), 1));
        Assert.False(Check(connection, new ExistsRule("users", "id").WhereNot("type", new[] { "foo", "bar" }), 1));
        Assert.True(Check(connection, new ExistsRule("users", "id").Where("type", Kind.Foo), 1));
        Assert.True(Check(connection, new ExistsRule("users", "id").WhereIn("type", new[] { Kind.Foo, Kind.Bar }), 2));
        Assert.True(Check(connection, new ExistsRule("users", "id").WhereIn("type", Kind.Foo), 1));
        Assert.False(Check(connection, new ExistsRule("users", "id").WhereIn("type", Array.Empty<string>()), 1));
    }

    private enum Kind { [JsonStringEnumMemberName("foo")] Foo, [JsonStringEnumMemberName("bar")] Bar }

    [Fact]
    public void SoftDeleteAndBooleanConstraintsApplyToBothRules()
    {
        using var connection = Open();
        Assert.False(Check(connection, new ExistsRule("users", "id").WithoutTrashed(), 3));
        Assert.True(Check(connection, new ExistsRule("users", "id").OnlyTrashed(), 3));
        Assert.True(Check(connection, new UniqueRule("users", "id").WithoutTrashed(), 3));
        Assert.False(Check(connection, new UniqueRule("users", "id").OnlyTrashed(), 3));
        Assert.False(Check(connection, new UniqueRule("users", "id").Where("active", false), 1));
        Assert.True(Check(connection, new UniqueRule("users", "id").Where("active", false), 2));
    }

    [Fact]
    public void ModelsSupplyTableNamesAndIgnoredPrimaryKeys()
    {
        using var connection = Open();
        var model = new UserStub(); model.SetAttribute("custom_id", "key-1"); model.SetAttribute("id", 1);
        var rule = UniqueRule.ForModel<UserStub>("type").Ignore(model);
        Assert.Equal("unique:users,type,\"key-1\",custom_id", rule.ToString());
        Assert.True(Check(connection, rule, "foo"));
        Assert.True(Check(connection, UniqueRule.ForModel<UserStub>("type").IgnoreModel(model, "id"), "foo"));
        model.SetAttribute("custom_id", null);
        Assert.Equal("unique:users,type,NULL,custom_id", new UniqueRule("users", "type").Ignore(model).ToString());
        Assert.Equal("exists:no_table_names,NULL", ExistsRule.ForModel<NoTableName>().ToString());
    }

    [Fact]
    public void QualifiedModelTablesAndExplicitConnectionsRetainTheirMeaning()
    {
        using var connection = Open(); string? selected = "unresolved";
        var verifier = new SqlitePresenceVerifier(name => { selected = name; return connection; });
        var validator = Validator(ExistsRule.ForModel<QualifiedUser>("id"), verifier);
        Assert.Equal(0, validator.Validate(JsonSerializer.SerializeToElement(new { value = 1 })).Count); Assert.Null(selected);
        var named = Validator(ExistsRule.ForModel<UserStub>("id", "write"), verifier);
        Assert.Equal(0, named.Validate(JsonSerializer.SerializeToElement(new { value = 1 })).Count); Assert.Equal("write", selected);
        Assert.Equal("exists:write.users,id", ExistsRule.ForModel<UserStub>("id", "write").ToString());
    }

    [Fact]
    public void RegistrationSnapshotsConditionsMembershipValuesAndIgnoredModels()
    {
        using var connection = Open(); var types = new[] { "foo", "bar" };
        var rule = new ExistsRule("users", "id").WhereIn("type", types);
        JsonValidationOptions? configuration = null;
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "eligible" }, options =>
        { configuration = options; options.PresenceVerifier = new SqlitePresenceVerifier(connection); options.DatabaseRules.Add("eligible", rule); });
        types[0] = "baz"; rule.Where("type", "other"); Assert.NotNull(configuration); configuration.DatabaseRules.Clear();
        Assert.Equal(0, validator.Validate(JsonSerializer.SerializeToElement(new { value = 1 })).Count);
        Assert.True(validator.Validate(JsonSerializer.SerializeToElement(new { value = 3 })).Has("value"));
        var model = new UserStub(); model.SetAttribute("custom_id", "key-1");
        var unique = new UniqueRule("users", "type").Ignore(model); model.SetAttribute("custom_id", "key-2");
        Assert.True(Check(connection, unique, "foo"));
    }

    [Fact]
    public void NamedBuildersUsePresenceGatingAndCanonicalMessageNames()
    {
        using var connection = Open();
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "integer|eligible" }, options =>
        {
            options.PresenceVerifier = new SqlitePresenceVerifier(connection);
            options.DatabaseRules.Add("eligible", new ExistsRule("users", "id").WhereIn("type", new[] { "foo" }));
            options.Messages.Add("exists", "not eligible");
        });
        Assert.Equal("The value field must be an integer.", validator.Validate(JsonSerializer.SerializeToElement(new { value = "bad" })).First());
        Assert.Equal("not eligible", validator.Validate(JsonSerializer.SerializeToElement(new { value = 2 })).First());
    }

    [Fact]
    public void QueryConditionSnapshotsProtectMarkersAndIgnoreFalseyIdsLikeLaravel()
    {
        var conditions = new ExistsRule("users").Where("type", "NOT_NULL").WhereNull("deleted_at").QueryConditions();
        Assert.IsType<Action<SqliteQueryBuilder>>(conditions["0"]); Assert.Equal("NULL", conditions["deleted_at"]);
        Assert.Equal("unique:users,NULL,NULL,id", new UniqueRule("users").Ignore(0).ToString());
        Assert.Equal("unique:users,NULL,NULL,id", new UniqueRule("users").Ignore("0").ToString());
        Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["value"] = "eligible:ignored" },
            options => options.DatabaseRules.Add("eligible", new ExistsRule("users"))));
    }

    public sealed class UserStub : Model { public override string Table => "users"; public override string KeyName => "custom_id"; public override string KeyType => "string"; }
    public sealed class QualifiedUser : Model { public override string Table => "main.users"; }
    public sealed class NoTableName : Model { }

    private static bool Check(SqliteConnection connection, DatabaseValidationRule rule, object value) =>
        Validator(rule, new SqlitePresenceVerifier(connection)).Validate(JsonSerializer.SerializeToElement(new { value })).Count == 0;
    private static JsonValidator Validator(DatabaseValidationRule rule, IPresenceVerifier verifier) =>
        new(new Dictionary<string, string> { ["value"] = "eligible" }, options =>
        { options.PresenceVerifier = verifier; options.DatabaseRules.Add("eligible", rule); });

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            create table users(id integer primary key,custom_id text,type text,active integer,deleted_at text);
            insert into users values (1,'key-1','foo',0,null),(2,'key-2','bar',1,null),(3,'key-3','baz',1,'2024-01-01'),
            (4,'key-4','other',1,null),(5,'key-5','baz',1,null),(6,'key-6','NOT_NULL',1,null),(7,'key-7','NULL',1,null),
            (8,'key-8','!bar',1,null),(10,'key-10',null,1,null);
            """;
        command.ExecuteNonQuery(); return connection;
    }
}
