using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class DatabaseValidationRuleTests
{
    // ValidationValidatorTest::testValidateUnique.
    [Theory]
    [InlineData("unique:users", "users", "email", null, null, null)]
    [InlineData("unique:connection.users", "users", "email", null, null, "connection")]
    [InlineData("unique:users,email_addr,1", "users", "email_addr", "1", "id", null)]
    [InlineData("unique:users,email_addr,1,id_col", "users", "email_addr", "1", "id_col", null)]
    [InlineData("unique:users,email_addr,NULL,id_col,foo,bar", "users", "email_addr", null, "id_col", null)]
    [InlineData("unique:users,NULL,+1", "users", "email", "1", "id", null)]
    [InlineData("unique:users,email,001", "users", "email", "001", "id", null)]
    [InlineData("unique:users,email,null", "users", "email", null, "id", null)]
    public void UniquePassesTheExpectedArgumentsToTheVerifier(string declaration, string table, string column, string? ignore, string? idColumn, string? connection)
    {
        var verifier = new RecordingVerifier { CountResult = 0 };
        var validator = Validator("email", declaration, verifier);
        Assert.Equal(0, validator.Validate(Parse("{\"email\":\"foo\"}")).Count);
        var call = Assert.Single(verifier.Calls);
        Assert.Equal(table, call.Table); Assert.Equal(column, call.Column); Assert.Equal("foo", call.Value);
        Assert.Equal(ignore, call.Ignore); Assert.Equal(idColumn, call.IdColumn); Assert.Equal(connection, call.Connection);
        if (declaration.Contains("foo,bar", StringComparison.Ordinal)) Assert.Equal("bar", call.Extra!["foo"]);
        else Assert.Empty(call.Extra!);
        verifier.CountResult = 1;
        Assert.Equal("The email has already been taken.", validator.Validate(Parse("{\"email\":\"foo\"}")).First());
    }

    // testValidationExists and testValidateUniqueAndExistsSendsCorrectFieldNameToDBWithArrays.
    [Theory]
    [InlineData("email", "exists:users", "{\"email\":\"foo\"}", "email", null)]
    [InlineData("email", "exists:connection.users", "{\"email\":\"foo\"}", "email", "connection")]
    [InlineData("email", "exists:users,email_addr", "{\"email\":\"foo\"}", "email_addr", null)]
    [InlineData("*.email", "exists:users", "[{\"email\":\"foo\"}]", "email", null)]
    [InlineData("users.*.email", "exists:users", "{\"users\":[{\"email\":\"foo\"}]}", "email", null)]
    [InlineData("profile.email", "exists:users", "{\"profile\":{\"email\":\"foo\"}}", "profile.email", null)]
    [InlineData("users.*", "exists:users", "{\"users\":[\"foo\"]}", "users.0", null)]
    public void ExistsInfersColumnsAccordingToTheOriginatingAttribute(string attribute, string declaration, string json, string column, string? connection)
    {
        var verifier = new RecordingVerifier { CountResult = 1 };
        Assert.Equal(0, Validator(attribute, declaration, verifier).Validate(Parse(json)).Count);
        var call = Assert.Single(verifier.Calls); Assert.Equal(column, call.Column); Assert.Equal(connection, call.Connection);
        Assert.Equal("foo", call.Value); Assert.Null(call.Ignore); Assert.Null(call.IdColumn);
    }

    [Theory]
    [InlineData("[\"foo\",\"foo\"]", 1, true)]
    [InlineData("[\"foo\",\"bar\"]", 1, false)]
    [InlineData("[\"foo\",\"bar\"]", 2, true)]
    [InlineData("{\"a\":\"foo\",\"b\":\"foo\"}", 1, true)]
    [InlineData("[1,\"1\"]", 1, true)]
    public void ArrayExistsComparesTheDistinctInputCount(string array, long matches, bool passes)
    {
        var verifier = new RecordingVerifier { MultiResult = matches };
        var errors = Validator("email", "exists:users,email_addr", verifier).Validate(Parse("{\"email\":" + array + "}"));
        Assert.Equal(passes, errors.Count == 0); Assert.True(Assert.Single(verifier.Calls).Multi);
        if (!passes) Assert.Equal("The selected email is invalid.", errors.First());
    }

    [Fact]
    public void EmptyArrayExistsDoesNotRequireAVerifier()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["ids"] = "exists:users,id" });
        Assert.Equal(0, validator.Validate(Parse("{\"ids\":[]}")).Count);
        Assert.Equal(0, validator.Validate(Parse("{\"ids\":{}}")).Count);
    }

    [Fact]
    public void ExtraConditionsAreForwardedAndDuplicateColumnsRemainConjunctive()
    {
        var verifier = new RecordingVerifier { CountResult = 1 };
        var validator = Validator("email", "exists:users,email,account_id,1,name,taylor", verifier);
        Assert.Equal(0, validator.Validate(Parse("{\"email\":\"foo\"}")).Count);
        Assert.Equal("1", verifier.Calls[0].Extra!["account_id"]); Assert.Equal("taylor", verifier.Calls[0].Extra!["name"]);
        using var connection = Open(); var real = new SqlitePresenceVerifier(connection);
        var duplicate = Validator("id", "exists:users,id,status,!inactive,status,!deleted", real);
        Assert.Equal(0, duplicate.Validate(Parse("{\"id\":1}")).Count);
        Assert.True(duplicate.Validate(Parse("{\"id\":2}")).Has("id"));
        Assert.True(duplicate.Validate(Parse("{\"id\":3}")).Has("id"));
    }

    [Fact]
    public void UniqueExcludedIdsResolveWildcardReferencesAndStripSlashes()
    {
        var verifier = new RecordingVerifier();
        var validator = Validator("users.*.email", "unique:users,email,[users.*.id]", verifier);
        Assert.Equal(0, validator.Validate(Parse("{\"users\":[{\"email\":\"foo\",\"id\":1},{\"email\":\"bar\",\"id\":\"a\\\\b\"}]}")).Count);
        Assert.Equal(new object?[] { "1", "ab" }, verifier.Calls.Select(call => call.Ignore));
        Assert.All(verifier.Calls, call => Assert.Equal("id", call.IdColumn));
    }

    [Fact]
    public void UniqueIgnoredReferencesRetainLiteralDotsInWildcardKeys()
    {
        var verifier = new RecordingVerifier();
        var validator = Validator("users.*.email", "unique:users,email,[users.*.id]", verifier);
        Assert.Equal(0, validator.Validate(Parse("{\"users\":{\"a.b\":{\"id\":42,\"email\":\"taken\"}}}")).Count);
        Assert.Equal("42", Assert.Single(verifier.Calls).Ignore);
    }

    [Fact]
    public void EarlierFailuresNullableMissingAndExclusionsAvoidPresenceQueries()
    {
        var verifier = new RecordingVerifier();
        var validator = new JsonValidator(new Dictionary<string, string>
        {
            ["id"] = "integer|exists:users,id", ["missing"] = "unique:users", ["nil"] = "nullable|exists:users",
            ["blank"] = "exists:users", ["hidden"] = "exclude|exists:users"
        }, options => options.PresenceVerifier = verifier);
        var errors = validator.Validate(Parse("{\"id\":\"foo\",\"nil\":null,\"blank\":\"\",\"hidden\":1}"));
        Assert.Equal(new[] { "id" }, errors.Keys); Assert.Empty(verifier.Calls);
        verifier.CountResult = 1;
        Assert.Equal(0, validator.Validate(Parse("{\"id\":\"1\"}")).Count); Assert.Single(verifier.Calls);
    }

    [Fact]
    public void RealSqliteChecksExistenceUniquenessAndIgnoredRecords()
    {
        using var connection = Open(); var verifier = new SqlitePresenceVerifier(connection);
        Assert.Equal(0, Validator("email", "exists:users", verifier).Validate(Parse("{\"email\":\"taken\"}")).Count);
        Assert.True(Validator("email", "unique:users", verifier).Validate(Parse("{\"email\":\"taken\"}")).Has("email"));
        Assert.Equal(0, Validator("email", "unique:users,email,1", verifier).Validate(Parse("{\"email\":\"taken\"}")).Count);
        Assert.Equal(0, Validator("email", "unique:users", verifier).Validate(Parse("{\"email\":\"new\"}")).Count);
        Assert.True(Validator("email", "unique:users,email,anything' OR 1=1 --", verifier).Validate(Parse("{\"email\":\"taken\"}")).Has("email"));
    }

    [Fact]
    public void PerCallVerifierOverridesConfigurationAcrossAllEntryPoints()
    {
        var configured = new RecordingVerifier { CountResult = 0 }; var supplied = new RecordingVerifier { CountResult = 1 };
        var validator = Validator("id", "exists:users", configured); var input = Parse("{\"id\":1}");
        Assert.Equal(0, validator.Validate(input, supplied).Count); validator.ValidateOrThrow(input, supplied);
        Assert.Equal(1L, validator.Validated(input, supplied)["id"]); Assert.Equal(1, validator.Safe(input, supplied).Integer("id"));
        Assert.Equal(1L, validator.Safe(input, ["id"], supplied)["id"]); Assert.Empty(configured.Calls);
        Assert.Throws<ValidationException>(() => validator.Safe(input));
    }

    [Fact]
    public void ConditionalRulesMessagesAndReplacersRetainDatabaseMetadata()
    {
        var verifier = new RecordingVerifier { CountResult = 1 };
        var validator = new JsonValidator(new Dictionary<string, string> { ["users.*.email"] = "string" }, options =>
        {
            options.PresenceVerifier = verifier;
            options.Sometimes("users.*.email", "unique:users,email,[users.*.id]", _ => true);
            options.Attributes.Add("users.*.email", "email address"); options.Messages.Add("unique", ":Attribute already exists.");
            options.Replacers.Add("unique", context => { Assert.Equal("[users.0.id]", context.Parameters[2]); return context.Message; });
        });
        Assert.Equal("Email address already exists.", validator.Validate(Parse("{\"users\":[{\"id\":1,\"email\":\"taken\"}]}")).First());
    }

    [Theory]
    [InlineData("exists")]
    [InlineData("unique")]
    [InlineData("exists:")]
    [InlineData("exists:users,id,tenant")]
    [InlineData("unique:users,email,NULL,id,tenant")]
    public void InvalidDeclarationsFailAtConstruction(string rule)
        => Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["id"] = rule }));

    [Fact]
    public void MissingVerifierAndDatabaseFailuresPropagate()
    {
        var missing = new JsonValidator(new Dictionary<string, string> { ["id"] = "exists:users" });
        Assert.Throws<InvalidOperationException>(() => missing.Validate(Parse("{\"id\":1}")));
        using var connection = Open();
        Assert.Throws<SqliteException>(() => Validator("id", "exists:absent", new SqlitePresenceVerifier(connection)).Validate(Parse("{\"id\":1}")));
    }

    private sealed record Call(string Table, string Column, object? Value, object? Ignore, string? IdColumn,
        IReadOnlyDictionary<string, object?>? Extra, string? Connection, bool Multi);
    private sealed class RecordingVerifier : IPresenceVerifier
    {
        public long CountResult { get; set; }
        public long MultiResult { get; set; }
        public List<Call> Calls { get; } = [];
        public long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null,
            IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null)
        { Calls.Add(new(collection, column, value, excludeId, idColumn, extra, connectionName, false)); return CountResult; }
        public long GetMultiCount<T>(string collection, string column, IEnumerable<T> values, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null)
        { Calls.Add(new(collection, column, values.Cast<object?>().ToArray(), null, null, extra, connectionName, true)); return MultiResult; }
    }

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "create table users(id integer primary key,email text,status text); insert into users values (1,'taken','active'),(2,'inactive','inactive'),(3,'deleted','deleted')";
        command.ExecuteNonQuery(); return connection;
    }
    private static JsonValidator Validator(string attribute, string declaration, IPresenceVerifier verifier) =>
        new(new Dictionary<string, string> { [attribute] = declaration }, options => options.PresenceVerifier = verifier);
    private static JsonElement Parse(string json) => JsonSerializer.Deserialize<JsonElement>(json);
}
