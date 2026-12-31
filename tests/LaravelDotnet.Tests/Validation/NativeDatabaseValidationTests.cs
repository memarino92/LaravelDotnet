using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Validation;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeDatabaseValidationTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-database.json")));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedLaravelVerifierCalls(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var native = FilePresenceValidationTests.Native(row.GetProperty("input"));
        var input = native is Dictionary<string, object?> map ? map : ((object?[])native!).Select((value, index) => KeyValuePair.Create(index.ToString(System.Globalization.CultureInfo.InvariantCulture), value)).ToDictionary();
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value));
        var expectedCalls = row.TryGetProperty("calls", out var calls) ? calls.EnumerateArray().Select(value => value.Clone()).ToArray() : [];
        var verifier = new RecordingVerifier(expectedCalls);
        var validator = new FileValidator(rules, options =>
        {
            options.PresenceVerifier = verifier;
            options.DatabaseStringValue = _ => "reference-upload";
            foreach (var property in row.GetProperty("templates").EnumerateObject()) options.Messages[property.Name] = property.Value.GetString()!;
        });
        if (row.TryGetProperty("exception", out var exception))
        {
            Assert.Equal(exception.GetString(), Assert.Throws<ArgumentException>(() => validator.Validate(input)).Message);
            return;
        }
        var errors = validator.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Reference case {number}");
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
        NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errors")), errors.ToDictionary());
        Assert.Equal(expectedCalls.Length, verifier.Calls.Count);
        for (var index = 0; index < expectedCalls.Length; index++) NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(expectedCalls[index]), verifier.Calls[index], $"Reference case {number}, call {index}");
    }

    [Fact]
    public void DatabaseBuildersSnapshotConditionsAndIgnoreIdsAgainstSqlite()
    {
        using var connection = OpenDatabase(); var verifier = new SqlitePresenceVerifier(connection);
        var exists = new ExistsRule("users", "email").Where("tenant_id", 7).Using(query => query.Where("status", "active"));
        var unique = new UniqueRule("users", "email").Where("tenant_id", 7).Ignore(1);
        var validator = new FileValidator(new Dictionary<string, object[]> { ["member"] = [exists], ["email"] = ["available_email"] }, options =>
        { options.PresenceVerifier = verifier; options.DatabaseRules["available_email"] = unique; });
        exists.Where("status", "inactive"); unique.Ignore(2);
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["member"] = "foo@example.test", ["email"] = "foo@example.test" }).Count);
        var errors = validator.Validate(new Dictionary<string, object?> { ["member"] = "bar@example.test", ["email"] = "bar@example.test" });
        Assert.Equal(new[] { "member", "email" }, errors.ToDictionary().Keys);
        Assert.Equal("The selected member is invalid.", errors.First("member"));
        Assert.Equal("The email has already been taken.", errors.First("email"));
    }

    [Fact]
    public void ExplicitVerifierOverridesConfiguredVerifierAndSafePreservesNativeValues()
    {
        using var connection = OpenDatabase(); var verifier = new SqlitePresenceVerifier(connection);
        var validator = new FileValidator(new Dictionary<string, string> { ["email"] = "unique:users,email" }, options => options.PresenceVerifier = new RejectingVerifier());
        var input = new Dictionary<string, object?> { ["email"] = "new@example.test", ["private"] = "hidden" };
        Assert.Equal(0, validator.Validate(input, verifier).Count);
        Assert.Equal(new[] { "email" }, validator.Validated(input, verifier).Keys);
        Assert.Equal("new@example.test", validator.Safe(input, verifier).Input("email"));
        Assert.Throws<ArgumentNullException>(() => validator.Validate(input, (IPresenceVerifier)null!));
    }

    [Fact]
    public void NativeGuardsAndPriorFailuresAvoidUnnecessaryVerifierResolution()
    {
        Assert.Equal(0, new FileValidator(new Dictionary<string, string> { ["ids"] = "exists:users,id" }).Validate(new Dictionary<string, object?> { ["ids"] = Array.Empty<object>() }).Count);
        Assert.Equal(0, new FileValidator(new Dictionary<string, string> { ["x"] = "nullable|unique:users" }).Validate(new Dictionary<string, object?> { ["x"] = null }).Count);
        Assert.Equal(0, new FileValidator(new Dictionary<string, string> { ["x"] = "exclude|exists:users" }).Validate(new Dictionary<string, object?> { ["x"] = "bad" }).Count);
        var verifier = new RecordingVerifier([]);
        var errors = new FileValidator(new Dictionary<string, string> { ["x"] = "integer|exists:users,id" }).Validate(new Dictionary<string, object?> { ["x"] = "bad" }, verifier);
        Assert.Equal("The x field must be an integer.", errors.First()); Assert.Empty(verifier.Calls);
        Assert.Throws<InvalidOperationException>(() => new FileValidator(new Dictionary<string, string> { ["x"] = "exists:users" }).Validate(new Dictionary<string, object?> { ["x"] = 1 }));
    }

    [Fact]
    public void UploadArrayComparisonUsesExplicitServerIdentityAndPreservesOriginalObjects()
    {
        using var firstBytes = new MemoryStream("first"u8.ToArray()); using var secondBytes = new MemoryStream("second"u8.ToArray());
        var first = new FormFile(firstBytes, 0, firstBytes.Length, "photo", "same.txt"); var second = new FormFile(secondBytes, 0, secondBytes.Length, "photo", "same.txt");
        var input = new Dictionary<string, object?> { ["photos"] = new[] { first, second } };
        var verifier = new RecordingVerifier([JsonSerializer.SerializeToElement(new { result = 1 })]);
        var validator = new FileValidator(new Dictionary<string, string> { ["photos"] = "exists:files,path" }, options =>
        { options.PresenceVerifier = verifier; options.DatabaseStringValue = value => ReferenceEquals(value, first) ? "/owned/first" : "/owned/second"; });
        Assert.Equal(1, validator.Validate(input).Count);
        var sent = Assert.IsType<object?[]>(Assert.Single(verifier.Calls)["value"]); Assert.Same(first, sent[0]); Assert.Same(second, sent[1]);
        var samePathVerifier = new RecordingVerifier([JsonSerializer.SerializeToElement(new { result = 1 })]);
        var samePath = new FileValidator(new Dictionary<string, string> { ["photos"] = "exists:files,path" }, options =>
        { options.PresenceVerifier = samePathVerifier; options.DatabaseStringValue = _ => "/owned/shared"; });
        Assert.Equal(0, samePath.Validate(input).Count);
        Assert.Throws<InvalidOperationException>(() => new FileValidator(new Dictionary<string, string> { ["photos"] = "exists:files,path" }).Validate(input));
        Assert.Equal(0, firstBytes.Position); Assert.Equal(0, secondBytes.Position);
    }

    [Fact]
    public void IgnoreReferencesReadCurrentNativeDataAfterExcludedDescendantsAreRemoved()
    {
        using var connection = OpenDatabase(); var verifier = new SqlitePresenceVerifier(connection);
        var input = new Dictionary<string, object?> { ["profile"] = new Dictionary<string, object?> { ["id"] = 1 }, ["email"] = "foo@example.test" };
        var beforeRemoval = new FileValidator(new Dictionary<string, string> { ["profile"] = "exclude", ["email"] = "unique:users,email,[profile.id]" }, options => options.PresenceVerifier = verifier);
        Assert.Equal(0, beforeRemoval.Validate(input).Count);
        var afterRemoval = new FileValidator(new Dictionary<string, string> { ["profile"] = "exclude", ["profile.id"] = "nullable", ["email"] = "unique:users,email,[profile.id]" }, options => options.PresenceVerifier = verifier);
        Assert.Equal("The email has already been taken.", afterRemoval.Validate(input).First());
        Assert.Equal(1, ((Dictionary<string, object?>)input["profile"]!)["id"]);
    }

    [Fact]
    public void WildcardMessagesAndReplacersReceiveBoundDatabaseParameters()
    {
        var verifier = new RecordingVerifier([JsonSerializer.SerializeToElement(new { result = 1 })]);
        var validator = new FileValidator(new Dictionary<string, string> { ["users.*.email"] = "unique:users,email,[users.*.id]" }, options =>
        {
            options.PresenceVerifier = verifier; options.Attributes["users.*.email"] = "Email :position";
            options.Messages["unique"] = "Value :attribute is taken.";
            options.Replacers["unique"] = context => { Assert.Equal("[users.0.id]", context.Parameters[2]); return context.Message; };
        });
        Assert.Equal("Value Email 1 is taken.", validator.Validate(new Dictionary<string, object?> { ["users"] = new[] { new Dictionary<string, object?> { ["id"] = 4, ["email"] = "foo" } } }).First());
    }

    [Fact]
    public void ModelDatabaseBuildersRetainTableAndIgnoredModelKeyMetadata()
    {
        var verifier = new RecordingVerifier([JsonSerializer.SerializeToElement(new { result = 0 })]);
        var model = new FluentDatabaseRuleTests.UserStub(); model.SetAttribute("custom_id", "row-key");
        var rule = UniqueRule.ForModel<FluentDatabaseRuleTests.UserStub>("email").IgnoreModel(model);
        var validator = new FileValidator(new Dictionary<string, object[]> { ["email"] = [rule] });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["email"] = "foo" }, verifier).Count);
        var call = Assert.Single(verifier.Calls); Assert.Equal("users", call["table"]); Assert.Equal("custom_id", call["idColumn"]); Assert.Equal("row-key", call["ignore"]);
    }

    private static SqliteConnection OpenDatabase()
    {
        var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "create table users (id integer primary key, email text, tenant_id integer, status text); insert into users values (1, 'foo@example.test', 7, 'active'), (2, 'bar@example.test', 7, 'inactive');";
        command.ExecuteNonQuery(); return connection;
    }

    private sealed class RejectingVerifier : IPresenceVerifier
    {
        public long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) => throw new InvalidOperationException("Configured verifier should be overridden.");
        public long GetMultiCount<T>(string collection, string column, IEnumerable<T> values, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) => throw new InvalidOperationException("Configured verifier should be overridden.");
    }

    private static object[] Declaration(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
        JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : Builder(item)).ToArray(),
        _ => [Builder(value)]
    };

    private static DatabaseValidationRule Builder(JsonElement value)
    {
        var parts = value.GetProperty("declaration").GetString()!.Split(':', 2)[1].Split(',');
        var column = parts.Length < 2 || parts[1] == "NULL" ? null : parts[1];
        if (value.GetProperty("$database").GetString() == "unique")
        {
            var rule = new UniqueRule(parts[0], column);
            for (var index = 0; index < value.GetProperty("callbacks").GetInt32(); index++) rule.Using(_ => { });
            return rule;
        }
        else
        {
            var rule = new ExistsRule(parts[0], column);
            for (var index = 0; index < value.GetProperty("callbacks").GetInt32(); index++) rule.Using(_ => { });
            return rule;
        }
    }

    private sealed class RecordingVerifier(JsonElement[] expected) : IPresenceVerifier
    {
        public List<Dictionary<string, object?>> Calls { get; } = [];
        public long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) => Record("getCount", collection, column, value, excludeId, idColumn, extra, connectionName);
        public long GetMultiCount<T>(string collection, string column, IEnumerable<T> values, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) => Record("getMultiCount", collection, column, values.Cast<object?>().ToArray(), null, null, extra, connectionName);
        private long Record(string method, string table, string column, object? value, object? ignore, string? idColumn, IReadOnlyDictionary<string, object?>? extra, string? connection)
        {
            var result = Calls.Count < expected.Length ? expected[Calls.Count].GetProperty("result").GetInt64() : 0;
            Calls.Add(new() { ["result"] = result, ["method"] = method, ["table"] = table, ["column"] = System.Text.RegularExpressions.Regex.Replace(column, @"__(dot|asterisk)__[a-f0-9]{32}", "__$1__{placeholder}"), ["value"] = value, ["ignore"] = ignore, ["idColumn"] = idColumn,
                ["extra"] = extra?.ToDictionary(pair => pair.Key, pair => pair.Value is Action<SqliteQueryBuilder> ? new Dictionary<string, object?> { ["$callback"] = true } : pair.Value) ?? new(), ["connection"] = connection });
            return result;
        }
    }
}
