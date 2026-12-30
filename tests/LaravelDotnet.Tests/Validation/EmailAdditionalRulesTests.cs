using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class EmailAdditionalRulesTests
{
    // ValidationEmailRuleTest::testMacro's ends_with constraint, expressed as a .NET builder.
    [Fact]
    public void AdditionalRulesAppendAndSnapshotWithCanonicalDeclarations()
    {
        var policy = new EmailValidationRule().Rules("ends_with:@laravel.com").Rules("min:10");
        Assert.Equal("email|ends_with:@laravel.com|min:10", policy.ToString());
        Assert.True(policy.Passes("taylor@laravel.com"));
        Assert.False(policy.Passes("taylor@example.com"));
        Assert.False(policy.Passes("invalid"));
        var snapshot = policy.ToJsonRule();
        policy.Rules("max:1");
        Assert.False(policy.Passes("taylor@laravel.com"));
        using var input = JsonDocument.Parse("{\"x\":\"taylor@laravel.com\"}");
        Assert.Equal(0, Validator("x", snapshot).Validate(input.RootElement).Count);
        Assert.Throws<ArgumentNullException>(() => policy.Rules(null!));
        Assert.Throws<ArgumentException>(() => policy.Rules([null!]));
    }

    [Fact]
    public void WildcardFieldsKeepRootReferencesAndCustomRuleContext()
    {
        var seen = new List<string>();
        var rule = new EmailValidationRule().Rules("same:expected", "record").ToJsonRule(options =>
            options.CustomRules["record"] = new JsonValidationRule(context =>
            {
                Assert.Equal("Acme", context.GetValue("company").GetString());
                seen.Add(context.Attribute);
            }));
        var validator = Validator("rows.*.address", rule, options =>
        {
            options.Attributes["rows.*.address"] = "Contact :position";
            options.Attributes["expected"] = "approved address";
            options.Messages["same"] = "The :attribute must equal :other.";
        });
        using var input = JsonDocument.Parse("{\"company\":\"Acme\",\"expected\":\"taylor@laravel.com\",\"rows\":[{\"address\":\"taylor@laravel.com\"},{\"address\":\"other@laravel.com\"}]}");
        var errors = validator.Validate(input.RootElement);
        Assert.Equal("The Contact 2 must equal approved address.", errors.First("rows.1.address"));
        Assert.Equal(1, errors.Count);
        Assert.Equal(new[] { "rows.0.address", "rows.1.address" }, seen);
    }

    [Fact]
    public void LiteralKeysAndConstraintMessagesDoNotBecomeEmailFailures()
    {
        var rule = new EmailValidationRule().Rules("same:reference", "ends_with:@example.com").ToJsonRule();
        var validator = Validator(@"contact\.email", rule, options =>
        {
            options.Attributes[@"contact\.email"] = "Primary contact";
            options.Messages[@"contact\.email.ends_with"] = "Wrong :attribute suffix.";
            options.Messages["email"] = "Invalid mail :attribute.";
        });
        using var input = JsonDocument.Parse("{\"contact.email\":\"taylor@laravel.com\",\"reference\":\"taylor@laravel.com\",\"contact\":{\"email\":\"invalid\"}}");
        Assert.Equal(new[] { "Wrong Primary contact suffix." }, validator.Validate(input.RootElement).All());
    }

    [Fact]
    public void ChildConfigurationIsSnapshottedAndAfterCallbacksSeeFullInput()
    {
        JsonValidationOptions? childOptions = null;
        var configured = 0;
        var rule = new EmailValidationRule().Rules("ends_with:@laravel.com").ToJsonRule(options =>
        {
            configured++;
            childOptions = options;
            options.Messages["ends_with"] = "Child :attribute.";
            options.After.Add(context => Assert.Equal(42, context.Input.GetProperty("account").GetInt32()));
        });
        childOptions!.Messages["ends_with"] = "Changed.";
        var validator = Validator("x", rule, options =>
        {
            options.Attributes["x"] = "contact";
            options.Messages["ends_with"] = "Parent :attribute.";
        });
        using var input = JsonDocument.Parse("{\"x\":\"taylor@example.com\",\"account\":42}");
        Assert.Equal("Child contact.", validator.Validate(input.RootElement).First("x"));
        Assert.Equal("Child contact.", validator.Validate(input.RootElement).First("x"));
        Assert.Equal(1, configured);
    }

    [Fact]
    public void NestedRulesInheritPresenceAndRespectExplicitChildOverrides()
    {
        var inherited = new RecordingPresence(1);
        var child = new RecordingPresence(0);
        using var input = JsonDocument.Parse("{\"x\":\"taylor@laravel.com\"}");
        var rule = new EmailValidationRule().Rules("exists:users,email").ToJsonRule();
        Assert.Equal(0, Validator("x", rule).Validate(input.RootElement, inherited).Count);
        Assert.Equal(new[] { "users/email/taylor@laravel.com" }, inherited.Queries);
        var overrideRule = new EmailValidationRule().Rules("exists:users,email").ToJsonRule(options => options.PresenceVerifier = child);
        Assert.Equal(1, Validator("x", overrideRule).Validate(input.RootElement, inherited).Count);
        Assert.Single(inherited.Queries);
        Assert.Single(child.Queries);
    }

    [Fact]
    public void NestedDatesShareTheParentClockAndExplicitUtcOverridesInheritedTimezone()
    {
        var clock = new CountingClock(new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var zone = TimeZoneInfo.CreateCustomTimeZone("test/+14", TimeSpan.FromHours(14), "test", "test");
        JsonValidator Create(JsonValidationRule rule) => new(new Dictionary<string, string> { ["anchor"] = "date_equals:today", ["x"] = "policy" }, options =>
        {
            options.Clock = clock;
            options.TimeZone = zone;
            options.CustomRules["policy"] = rule;
        });
        var policy = new EmailValidationRule().PreventSpoofing().Rules("after:today");
        using var input = JsonDocument.Parse("{\"anchor\":\"2030-01-02\",\"x\":\"2030-01-02\"}");
        Assert.Equal(1, Create(policy.ToJsonRule()).Validate(input.RootElement).Count);
        Assert.Equal(1, clock.Reads);
        Assert.Equal(0, Create(policy.ToJsonRule(options => options.TimeZone = TimeZoneInfo.Utc)).Validate(input.RootElement).Count);
        Assert.Equal(2, clock.Reads);
        var explicitClock = new CountingClock(new DateTimeOffset(2040, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(1, Create(policy.ToJsonRule(options => options.Clock = explicitClock)).Validate(input.RootElement).Count);
        Assert.Equal(3, clock.Reads);
        Assert.Equal(1, explicitClock.Reads);
    }

    [Fact]
    public void DirectChecksWithConstraintsResolveDnsOnlyOnce()
    {
        var calls = 0;
        var policy = new EmailValidationRule().RfcCompliant().ValidateMxRecord((_, query) =>
        {
            calls++;
            return new(query == EmailDnsQuery.AddressAndMailExchange ? [new("MX", "mail.laravel.com")] : []);
        }).Rules("ends_with:@laravel.com");
        Assert.True(policy.Passes("taylor@laravel.com"));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void ForwardedMessagesDoNotReinterpretPlaceholdersInsideInput()
    {
        var rule = new EmailValidationRule().Rules("min:2").ToJsonRule();
        var validator = Validator("x", rule, options =>
        {
            options.Attributes["x"] = "contact";
            options.Messages["email"] = "Invalid :input for :attribute.";
        });
        using var input = JsonDocument.Parse("{\"x\":\"foo:attribute@example.com\"}");
        Assert.Equal("Invalid foo:attribute@example.com for contact.", validator.Validate(input.RootElement).First("x"));
    }

    private static JsonValidator Validator(string field, JsonValidationRule rule, Action<JsonValidationOptions>? configure = null) =>
        new(new Dictionary<string, string> { [field] = "policy" }, options => { options.CustomRules["policy"] = rule; configure?.Invoke(options); });

    private sealed class CountingClock(DateTimeOffset now) : TimeProvider
    {
        public int Reads { get; private set; }
        public override DateTimeOffset GetUtcNow() { Reads++; return now; }
    }
    private sealed class RecordingPresence(long count) : IPresenceVerifier
    {
        public List<string> Queries { get; } = [];
        public long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null,
            IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null)
        { Queries.Add($"{collection}/{column}/{value}"); return count; }
        public long GetMultiCount<T>(string collection, string column, IEnumerable<T> values,
            IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) => throw new InvalidOperationException("Expected one scalar value.");
    }
}
