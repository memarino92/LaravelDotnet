using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeFluentEmailTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-fluent-email.json"))); var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedNativeFluentEmail(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var files = new Dictionary<Microsoft.AspNetCore.Http.IFormFile, string>(ReferenceEqualityComparer.Instance);
        object? Native(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$file", out _))
            {
                var file = (Microsoft.AspNetCore.Http.IFormFile)FilePresenceValidationTests.Native(value)!; files.Add(file, value.GetProperty("emailFileText").GetString()!); return file;
            }
            if (value.ValueKind == JsonValueKind.Object && !value.EnumerateObject().Any(property => property.Name.StartsWith('$'))) return value.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value));
            if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Native).ToArray();
            return FilePresenceValidationTests.Native(value);
        }
        object[] Declaration(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
            JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : Builder(item)).ToArray(),
            _ => [Builder(value)]
        };
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value));
        var validator = new FileValidator(rules, options =>
        {
            options.EmailFileStringValue = file => files[file];
            foreach (var name in new[] { "templates", "customMessages" }) if (row.TryGetProperty(name, out var messages) && messages.ValueKind == JsonValueKind.Object) foreach (var message in messages.EnumerateObject())
            {
                if (name == "customMessages" && message.Name is "min" or "max" or "between") foreach (var key in options.Messages.Keys.Where(key => key.StartsWith(message.Name + ".", StringComparison.Ordinal)).ToArray()) options.Messages.Remove(key);
                options.Messages[message.Name.Replace("Illuminate\\Validation\\Rules\\Email", typeof(EmailValidationRule).FullName!, StringComparison.Ordinal)] = message.Value.GetString()!;
            }
            if (row.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object) foreach (var attribute in attributes.EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
        });
        var input = Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
        if (row.TryGetProperty("runtimeError", out _)) Assert.Throws<InvalidOperationException>(() => validator.Validate(input));
        else
        {
            var errors = validator.Validate(input);
            Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Native fluent email case {number}: {json}");
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
            NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errorMap")), errors.ToDictionary());
        }
    }

    [Fact]
    public void RegisteredPoliciesSnapshotChildConfigurationAndPreserveNativeCallbackValues()
    {
        var text = new EmailText("a@example.com"); JsonValidationOptions? captured = null; var configured = 0; var after = 0; var childCalls = 0; var parentCalls = 0;
        var policy = new EmailValidationRule().Rules("child_record", "parent_record");
        var callback = policy.ToJsonRule(options =>
        {
            configured++; captured = options;
            options.CustomRules["child_record"] = new JsonValidationRule(context => { childCalls++; Assert.Same(text, context.NativeValue); Assert.Equal(42, context.GetNativeValue("account")); });
            options.After.Add(context => { after++; Assert.Equal(42, context.Input.GetProperty("account").GetInt32()); });
        });
        captured!.CustomRules["child_record"] = new JsonValidationRule(_ => throw new InvalidOperationException("Configuration was not captured.")); policy.Rules("max:0");
        var validator = new FileValidator(new Dictionary<string, string> { ["rows.*.address"] = "policy" }, options =>
        {
            options.CustomRules["policy"] = callback;
            options.CustomRules["parent_record"] = new JsonValidationRule(context => { parentCalls++; Assert.Same(text, context.NativeValue); Assert.Equal("Acme", context.GetNativeValue("company")); });
        });
        var input = new Dictionary<string, object?> { ["account"] = 42, ["company"] = "Acme", ["rows"] = new[] { new Dictionary<string, object?> { ["address"] = text } } };
        Assert.Same(text, validator.Safe(input).Input("rows.0.address")); text.Value = "b@example.com";
        Assert.Equal(0, validator.Validate(input).Count); Assert.Equal(1, configured); Assert.Equal(2, after); Assert.Equal(2, childCalls); Assert.Equal(2, parentCalls);
    }

    [Fact]
    public void ChildFileChecksInheritTrustedTextAndContentAdaptersWithoutReplacingUploads()
    {
        using var stream = new MemoryStream("abc"u8.ToArray()); var file = new FormFile(stream, 0, 3, "address", "client@example.com");
        var policy = new EmailValidationRule().PreventSpoofing().Rules("file", "mimetypes:text/plain", "min:0", "inspect"); var reader = new ContentReader(); var textCalls = 0; var callbacks = 0;
        var validator = new FileValidator(new Dictionary<string, object[]> { ["address"] = [policy] }, options =>
        {
            options.EmailFileStringValue = value => { textCalls++; Assert.Same(file, value); return "server:/storage/file.txt"; };
            options.MimeTypeGuesser = reader;
            options.CustomRules["inspect"] = new JsonValidationRule(context => { callbacks++; Assert.Same(file, context.NativeValue); });
        });
        Assert.Same(file, validator.Safe(new Dictionary<string, object?> { ["address"] = file }).Input("address"));
        Assert.Equal(1, textCalls); Assert.Equal(1, reader.Calls); Assert.Equal(1, callbacks); Assert.Equal(0, stream.Position); Assert.True(stream.CanRead);
        var opaque = new FileValidator(new Dictionary<string, object[]> { ["address"] = [new EmailValidationRule().PreventSpoofing()] });
        Assert.Single(opaque.Validate(new Dictionary<string, object?> { ["address"] = file }).Get("address"));
        Assert.False(new FileValidationRule().Rules(new EmailValidationRule()).Passes(file));
    }

    [Fact]
    public void NestedPresenceChecksInheritNativeVerifiersAndHonorChildOverrides()
    {
        var parent = new Presence(1); var child = new Presence(0); var input = new Dictionary<string, object?> { ["address"] = "a@example.com" };
        var direct = new FileValidator(new Dictionary<string, object[]> { ["address"] = [new EmailValidationRule().Rules("lookup")] }, options => options.DatabaseRules["lookup"] = new ExistsRule("users", "email"));
        Assert.Equal(0, direct.Validate(input, parent).Count); Assert.Equal("a@example.com", Assert.Single(parent.Values));
        var configured = new EmailValidationRule().Rules("exists:users,email").ToJsonRule(options => options.PresenceVerifier = child);
        var registered = new FileValidator(new Dictionary<string, object[]> { ["address"] = [configured] });
        Assert.Single(registered.Validate(input, parent).Get("address")); Assert.Single(parent.Values); Assert.Equal("a@example.com", Assert.Single(child.Values));
    }

    [Fact]
    public void NestedDatesShareTheRunClockAndRetainExplicitChildTimezoneOverrides()
    {
        var clock = new CountingClock(new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero)); var zone = TimeZoneInfo.CreateCustomTimeZone("native-email/+14", TimeSpan.FromHours(14), "test", "test");
        FileValidator Create(object policy) => new(new Dictionary<string, object[]> { ["anchor"] = ["date_equals:today"], ["address"] = [policy] }, options => { options.Clock = clock; options.TimeZone = zone; });
        var input = new Dictionary<string, object?> { ["anchor"] = "2030-01-02", ["address"] = "2030-01-02" };
        var policy = new EmailValidationRule().PreventSpoofing().Rules("after:today");
        Assert.Single(Create(policy).Validate(input).Get("address")); Assert.Equal(1, clock.Reads);
        Assert.Equal(0, Create(policy.ToJsonRule(options => options.TimeZone = TimeZoneInfo.Utc)).Validate(input).Count); Assert.Equal(2, clock.Reads);
    }

    [Fact]
    public void ConditionalChildRulesAndForwardedMessagesRetainTheirContext()
    {
        var callback = new EmailValidationRule().ToJsonRule(options => options.Sometimes("address", "max:3", _ => true));
        var conditional = new FileValidator(new Dictionary<string, object[]> { ["address"] = [callback] });
        Assert.Single(conditional.Validate(new Dictionary<string, object?> { ["address"] = "a@example.com" }).Get("address"));
        var messages = new FileValidator(new Dictionary<string, object[]> { ["address"] = [new EmailValidationRule().Rules("min:2")] }, options =>
        { options.Attributes["address"] = "contact"; options.Messages["email"] = "Invalid :input for :attribute."; });
        Assert.Equal("Invalid foo:attribute@example.com for contact.", messages.Validate(new Dictionary<string, object?> { ["address"] = "foo:attribute@example.com" }).First("address"));
    }

    private sealed class EmailText(string text) { public string Value { get; set; } = text; public override string ToString() => Value; }
    private sealed class ContentReader : IFileMimeTypeGuesser
    {
        public int Calls { get; private set; }
        public string? GuessMimeType(Stream stream) { Calls++; Assert.Equal(0, stream.Position); Assert.Equal((int)'a', stream.ReadByte()); return "text/plain"; }
    }
    private sealed class Presence(int count) : IPresenceVerifier
    {
        public List<object?> Values { get; } = [];
        public long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) { Values.Add(value); return count; }
        public long GetMultiCount<T>(string collection, string column, IEnumerable<T> values, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) { Values.AddRange(values.Cast<object?>()); return count; }
    }
    private sealed class CountingClock(DateTimeOffset now) : TimeProvider { public int Reads { get; private set; } public override DateTimeOffset GetUtcNow() { Reads++; return now; } }

    private static EmailValidationRule Builder(JsonElement descriptor)
    {
        var flags = descriptor.GetProperty("$email"); var rule = new EmailValidationRule();
        if (flags.TryGetProperty("preventSpoofing", out var spoof) && spoof.GetBoolean()) rule.PreventSpoofing();
        if (flags.TryGetProperty("rfcCompliant", out var rfc) && rfc.GetBoolean()) rule.RfcCompliant();
        if (flags.TryGetProperty("strictRfcCompliant", out var strict) && strict.GetBoolean()) rule.Strict();
        if (flags.TryGetProperty("nativeValidation", out var filter) && filter.GetBoolean()) rule.WithNativeValidation();
        if (flags.TryGetProperty("nativeValidationWithUnicodeAllowed", out var unicode) && unicode.GetBoolean()) rule.WithNativeValidation(true);
        if (flags.TryGetProperty("validateMxRecord", out var dns) && dns.GetBoolean()) rule.ValidateMxRecord((host, query) => new(query == EmailDnsQuery.IPv6Address ? [] : [new("MX", host == "laravel.com" ? "mail.laravel.com" : ".")]));
        return rule.Rules(descriptor.GetProperty("additionalRules").EnumerateArray().Select(value => value.GetString()!).ToArray());
    }
}
