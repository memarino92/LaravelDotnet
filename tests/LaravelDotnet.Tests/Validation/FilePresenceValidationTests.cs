using System.Buffers;
using System.Text;
using LaravelDotnet.Support;
using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class FilePresenceValidationTests
{
    public static IEnumerable<object[]> LaravelCases() => ReadCases("file-presence-validation.json");
    public static IEnumerable<object[]> DependentCases() => ReadCases("dependent-file-presence.json");
    public static IEnumerable<object[]> ValueCases() => ReadCases("value-file-presence.json");
    public static IEnumerable<object[]> ConsentCases() => ReadCases("consent-file-presence.json");
    public static IEnumerable<object[]> AcceptanceCases() => ReadCases("native-acceptance.json");
    public static IEnumerable<object[]> ScalarCases() => ReadCases("native-scalar-validation.json");
    public static IEnumerable<object[]> ComparisonCases() => ReadCases("native-comparisons.json");
    public static IEnumerable<object[]> DigitCases() => ReadCases("native-digits.json");
    public static IEnumerable<object[]> MultipleCases() => ReadCases("native-multiple-of.json");
    public static IEnumerable<object[]> ArrayCases() => ReadCases("native-arrays.json");
    public static IEnumerable<object[]> JsonCases() => ReadCases("native-json.json");
    public static IEnumerable<object[]> TextCases() => ReadCases("native-text.json");
    public static IEnumerable<object[]> IdentifierCases() => ReadCases("native-identifiers.json");
    public static IEnumerable<object[]> UrlCases() => ReadCases("native-urls.json");
    public static IEnumerable<object[]> EmailCases() => ReadCases("native-email.json");
    public static IEnumerable<object[]> MembershipCases() => ReadCases("native-membership.json");
    public static IEnumerable<object[]> FieldEqualityCases() => ReadCases("native-field-equality.json");
    public static IEnumerable<object[]> ReferenceMembershipCases() => ReadCases("native-reference-membership.json");
    public static IEnumerable<object[]> ArrayContentCases() => ReadCases("native-array-content.json");
    public static IEnumerable<object[]> AffixCases() => ReadCases("native-affixes.json");
    public static IEnumerable<object[]> TimezoneCases() => ReadCases("native-timezones.json");
    public static IEnumerable<object[]> DateCases() => ReadCases("native-dates.json");
    public static IEnumerable<object[]> DateComparisonCases() => ReadCases("native-date-comparisons.json");
    public static IEnumerable<object[]> RegexCases() => ReadCases("native-regex.json");
    public static IEnumerable<object[]> DistinctCases() => ReadCases("native-distinct.json");
    private static IEnumerable<object[]> ReadCases(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name)));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void NativePresenceRulesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(DependentCases))]
    public void NativeDependentPresenceRulesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(ValueCases))]
    public void NativeValuePresenceRulesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(ConsentCases))]
    public void NativeConsentPresenceRulesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(AcceptanceCases))]
    public void NativeAcceptanceRulesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(ScalarCases))]
    public void NativeScalarRulesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(ComparisonCases))]
    public void NativeComparisonsMatchOriginalLaravelTests(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(DigitCases))]
    public void NativeDigitsMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(MultipleCases))]
    public void NativeMultiplesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(ArrayCases))]
    public void NativeArrayShapesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(JsonCases))]
    public void NativeJsonMatchesPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(TextCases))]
    public void NativeTextMatchesPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(IdentifierCases))]
    public void NativeIdentifiersMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(UrlCases))]
    public void NativeUrlsMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(EmailCases))]
    public void NativeEmailsMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(MembershipCases))]
    public void NativeMembershipMatchesPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(FieldEqualityCases))]
    public void NativeFieldEqualityMatchesPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(ReferenceMembershipCases))]
    public void NativeReferenceMembershipMatchesPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(ArrayContentCases))]
    public void NativeArrayContentMatchesPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(AffixCases))]
    public void NativeAffixesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(TimezoneCases))]
    public void NativeTimezonesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(DateCases))]
    public void NativeDatesMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(DateComparisonCases))]
    public void NativeDateComparisonsMatchPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(DistinctCases))]
    public void NativeDistinctMatchesPinnedLaravel(int number, string json) => VerifyCase(number, json);
    [Theory]
    [MemberData(nameof(RegexCases))]
    public void NativeRegexMatchesPinnedLaravel(int number, string json) => VerifyCase(number, json);
    private static void VerifyCase(int number, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var input = row.GetProperty("input").ValueKind == JsonValueKind.Array ? ((object?[])Native(row.GetProperty("input"))!).Select((item, index) => KeyValuePair.Create(index.ToString(System.Globalization.CultureInfo.InvariantCulture), item)).ToDictionary() : (Dictionary<string, object?>)Native(row.GetProperty("input"))!;
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value));
        var defaultMessages = row.TryGetProperty("useDefaultMessages", out var defaults) && defaults.GetBoolean();
        var validator = new FileValidator(rules, options =>
        {
            if (row.TryGetProperty("now", out var now)) options.Clock = new FixtureClock(DateTimeOffset.Parse(now.GetString()!, System.Globalization.CultureInfo.InvariantCulture));
            if (!defaultMessages && row.TryGetProperty("templates", out var templates)) ApplyMessages(options.Messages, templates);
            if (!defaultMessages && row.TryGetProperty("customMessages", out var messages)) ApplyMessages(options.Messages, messages);
            if (row.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object) foreach (var attribute in attributes.EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
            if (row.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Object) foreach (var field in values.EnumerateObject()) options.Values[field.Name] = field.Value.ValueKind == JsonValueKind.Array
                ? field.Value.EnumerateArray().Select((alias, index) => KeyValuePair.Create(index.ToString(System.Globalization.CultureInfo.InvariantCulture), alias.GetString()!)).ToDictionary()
                : field.Value.EnumerateObject().ToDictionary(alias => alias.Name, alias => alias.Value.GetString()!);
        });
        if (row.TryGetProperty("exception", out var exception))
        {
            Assert.Equal(exception.GetProperty("message").GetString(), Assert.Throws<ArgumentException>(() => validator.Validate(input)).Message);
            return;
        }
        var errors = validator.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"File presence case {number} ({row.GetProperty("source")}): {row.GetProperty("rules")}");
        var normalize = row.TryGetProperty("normalizeLiteralMarkers", out var markers) && markers.GetBoolean();
        string Normalize(string message) => normalize ? NormalizeLiteralMarkers(message) : message;
        var actualErrors = errors.ToDictionary().ToDictionary(pair => pair.Key, pair => pair.Value.Select(Normalize).ToArray());
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(message => message.GetString()), errors.All().Select(Normalize));
        if (row.TryGetProperty("errorMap", out var errorMap))
        {
            if (errorMap.ValueKind == JsonValueKind.Array)
            {
                Assert.Equal(errorMap.EnumerateArray().Select((_, index) => index.ToString(System.Globalization.CultureInfo.InvariantCulture)), actualErrors.Keys);
                foreach (var (item, index) in errorMap.EnumerateArray().Select((item, index) => (item, index)))
                    Assert.Equal(item.EnumerateArray().Select(message => message.GetString()), actualErrors[index.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            }
            else
            {
                Assert.Equal(errorMap.EnumerateObject().Select(property => property.Name), actualErrors.Keys);
                foreach (var property in errorMap.EnumerateObject()) Assert.Equal(property.Value.EnumerateArray().Select(message => message.GetString()), actualErrors[property.Name]);
            }
        }
    }
    private static void ApplyMessages(IDictionary<string, string> messages, JsonElement source, string prefix = "")
    {
        if (source.ValueKind != JsonValueKind.Object) return;
        foreach (var entry in source.EnumerateObject())
        {
            var key = prefix + entry.Name;
            if (entry.Value.ValueKind == JsonValueKind.Object) ApplyMessages(messages, entry.Value, key + ".");
            else messages[key] = entry.Value.GetString()!;
        }
    }
    internal static string NormalizeLiteralMarkers(string message) => System.Text.RegularExpressions.Regex.Replace(message,
        @"(__(?:dot|asterisk)__)[a-f0-9]{32}", "$1{placeholder}", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    [Fact]
    public void SharedJsonReferenceMessagesMatchTheSamePinnedScenarios()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "dependent-file-presence.json")));
        var rows = fixture.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("source").GetString()!.StartsWith("json", StringComparison.Ordinal)).ToArray();
        Assert.Equal(12, rows.Length);
        foreach (var row in rows)
        {
            var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetString()!);
            var validator = new JsonValidator(rules, options =>
            {
                if (!row.TryGetProperty("useDefaultMessages", out var defaults) || !defaults.GetBoolean())
                    foreach (var message in row.GetProperty("customMessages").EnumerateObject()) options.Messages[message.Name] = message.Value.GetString()!;
                var attributes = row.GetProperty("attributes");
                if (attributes.ValueKind == JsonValueKind.Object) foreach (var attribute in attributes.EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
            });
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(message => message.GetString()), validator.Validate(row.GetProperty("input")).All());
        }
    }
    [Fact]
    public void NativeKeyPresenceDistinguishesNullMissingAndStrictArrayIndexes()
    {
        using var nested = JsonDocument.Parse("{\"values\":[null,5]}");
        var file = new MetadataFile("x", 0);
        var calls = 0;
        var callback = new JsonValidationRule(context =>
        {
            calls++;
            Assert.True(context.HasNativeValue("nil")); Assert.Null(context.GetNativeValue("nil"));
            Assert.False(context.HasNativeValue("missing")); Assert.False(context.HasNativeValue("nil.child"));
            Assert.True(context.HasNativeValue("nested.values.0")); Assert.False(context.HasNativeValue("nested.values.00"));
            Assert.True(context.HasNativeValue(@"profile\.photo")); Assert.Same(file, context.GetNativeValue(@"profile\.photo"));
            Assert.Throws<ArgumentNullException>(() => context.HasNativeValue(null!));
        });
        var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = new FileValidationRule().Rules(callback) });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["x"] = file, ["nil"] = null, ["nested"] = nested.RootElement, ["profile.photo"] = file }).Count);
        Assert.Equal(1, calls);
        var jsonOnly = new JsonValidator(new Dictionary<string, string> { ["x"] = "probe" }, options =>
            options.CustomRules["probe"] = new JsonValidationRule(context => Assert.False(context.HasNativeValue("x"))));
        using var jsonInput = JsonDocument.Parse("{\"x\":1}");
        Assert.Equal(0, jsonOnly.Validate(jsonInput.RootElement).Count);
    }
    [Fact]
    public void FailedDependentPresenceStopsCallbacksWhileProhibitsCanContinue()
    {
        var calls = 0;
        var callback = new JsonValidationRule(_ => calls++);
        foreach (var name in new[] { "required_with", "required_with_all", "required_without", "required_without_all", "present_with", "present_with_all", "missing_with", "missing_with_all" })
        {
            var input = new Dictionary<string, object?>();
            if (!name.StartsWith("present", StringComparison.Ordinal)) input["x"] = null;
            if (!name.StartsWith("required_without", StringComparison.Ordinal)) input["other"] = new MetadataFile("other", 0);
            var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = new FileValidationRule().Nullable().Rules(name + ":other", callback) });
            Assert.True(validator.Validate(input).Count > 0);
            Assert.Equal(0, calls);
        }
        var subject = new MetadataFile("x", 0);
        var values = new Dictionary<string, object?> { ["x"] = subject, ["other"] = subject };
        var normal = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = new FileValidationRule().Rules("prohibits:other", callback) });
        Assert.Equal(1, normal.Validate(values).Count); Assert.Equal(1, calls);
        var bail = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = new FileValidationRule().Bail().Rules("prohibits:other", callback) });
        Assert.Equal(1, bail.Validate(values).Count); Assert.Equal(1, calls);
    }
    [Fact]
    public void FailedImplicitPresenceStopsCallbacksWhileProhibitionNeedsBail()
    {
        var calls = 0;
        var later = new JsonValidationRule(_ => calls++);
        foreach (var rule in new[] { "present", "filled", "missing" })
        {
            var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = new FileValidationRule().Nullable().Rules(rule, later) });
            var input = rule == "present" ? new Dictionary<string, object?>() : new Dictionary<string, object?> { ["x"] = null };
            Assert.True(validator.Validate(input).Count > 0);
            Assert.Equal(0, calls);
        }
        var file = new MetadataFile("empty.txt", 0);
        Assert.False(new FileValidationRule().Rules("prohibited", later).Passes(file));
        Assert.Equal(1, calls);
        Assert.False(new FileValidationRule().Bail().Rules("prohibited", later).Passes(file));
        Assert.Equal(1, calls);
    }
    [Fact]
    public void EmptySelectedUploadsRemainFilledAndNeverOpenStreams()
    {
        foreach (var name in new[] { "empty.txt", "" })
        {
            var file = new MetadataFile(name, 0);
            Assert.True(new FileValidationRule().Required().Rules("present", "filled").Passes(file));
            Assert.False(new FileValidationRule().Rules("prohibited").Passes(file));
            Assert.False(new FileValidationRule().Rules("missing").Passes(file));
        }
    }
    [Fact]
    public void WildcardLabelsLiteralKeysAndFirstFailureUseTheSharedErrorBag()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["uploads.*.file"] = "present|file", [@"profile\.photo"] = "prohibited" }, options =>
        {
            options.Attributes["uploads.*.file"] = "Upload :position";
            options.Messages["present"] = ":attribute must exist.";
        });
        var input = new Dictionary<string, object?>
        {
            ["uploads"] = new[] { new Dictionary<string, object?>(), new Dictionary<string, object?> { ["file"] = new MetadataFile("x", 0) } },
            ["profile.photo"] = new MetadataFile("x", 0)
        };
        Assert.Equal(new[] { "The profile.photo field is prohibited.", "Upload 1 must exist." }, validator.Validate(input).All());
        var stopped = new FileValidator(new Dictionary<string, string> { ["a"] = "present", ["b"] = "present" }, options => options.StopOnFirstFailure = true);
        Assert.Equal(new[] { "a" }, stopped.Validate(new Dictionary<string, object?>()).ToDictionary().Keys);
    }
    [Fact]
    public void ValueConditionsSnapshotBooleanHintsAndStopImplicitFailures()
    {
        var flag = new FileValidationRule().Rules("boolean");
        var calls = 0;
        var later = new JsonValidationRule(_ => calls++);
        var declarations = new Dictionary<string, FileValidationRule>
        {
            ["flag"] = flag, ["upload"] = new FileValidationRule().Nullable().Rules("required_if:flag,true", later)
        };
        // A fluent flag also has a file constraint; only the conditional's result matters here.
        var validator = new FileValidator(declarations);
        flag.Rules("prohibited"); declarations.Clear();
        var errors = validator.Validate(new Dictionary<string, object?> { ["flag"] = "1" });
        Assert.Equal(new[] { "The upload field is required when flag is 1." }, errors.ToDictionary()["upload"]);
        Assert.Equal(0, calls);
        var file = new MetadataFile("x", 0);
        foreach (var bail in new[] { false, true })
        {
            calls = 0;
            var policy = new FileValidationRule().Rules("prohibited_if:flag,enabled", later);
            if (bail) policy.Bail();
            var prohibited = new FileValidator(new Dictionary<string, FileValidationRule> { ["upload"] = policy });
            Assert.Equal(1, prohibited.Validate(new Dictionary<string, object?> { ["flag"] = "enabled", ["upload"] = file }).Count);
            Assert.Equal(bail ? 0 : 1, calls);
        }
    }
    [Fact]
    public void AcceptanceFailuresStopLaterCallbacksEvenWithNullablePolicies()
    {
        var calls = 0;
        var later = new JsonValidationRule(_ => calls++);
        foreach (var name in new[] { "accepted", "declined", "accepted_if:flag,enabled", "declined_if:flag,enabled" })
        {
            var validator = new FileValidator(new Dictionary<string, FileValidationRule>
            {
                ["consent"] = new FileValidationRule().Nullable().Rules(name, later)
            });
            var errors = validator.Validate(new Dictionary<string, object?> { ["flag"] = "enabled" });
            Assert.Equal(1, errors.Count);
            Assert.Equal(0, calls);
        }
    }
    [Fact]
    public void ComparisonNumericHintsDoNotLeakIntoLaterJsonRules()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-scalar-validation.json")));
        var rows = fixture.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("rules").TryGetProperty("upload", out var rule)
            && rule.GetString() is "size:2|gte:other" or "gte:other|size:2" or "bail|size:3|gte:other").ToArray();
        Assert.Equal(3, rows.Length);
        foreach (var row in rows)
        {
            var validator = new JsonValidator(new Dictionary<string, string> { ["upload"] = row.GetProperty("rules").GetProperty("upload").GetString()! });
            Assert.Equal(row.GetProperty("valid").GetBoolean(), validator.Validate(row.GetProperty("input")).Count == 0);
        }
    }
    [Fact]
    public void DigitReplacersRetainAllParametersAndFailuresRespectBail()
    {
        var calls = 0; var replacements = 0;
        foreach (var bail in new[] { false, true })
        {
            calls = 0;
            var validator = new FileValidator(new Dictionary<string, string>
            {
                ["code"] = (bail ? "bail|" : "") + "digits_between:2,3,ignored|later"
            }, options =>
            {
                options.CustomRules["later"] = new JsonValidationRule(_ => calls++);
                options.Replacers["digits_between"] = context =>
                {
                    replacements++;
                    Assert.Equal(new[] { "2", "3", "ignored" }, context.Parameters);
                    return "Invalid " + context.Attribute;
                };
            });
            Assert.Equal(new[] { "Invalid code" }, validator.Validate(new Dictionary<string, object?> { ["code"] = "1" }).All());
            Assert.Equal(bail ? 0 : 1, calls);
        }
        Assert.Equal(2, replacements);
    }
    [Fact]
    public void JsonMultipleMessagesMatchPinnedPlaceholderCasing()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-multiple-of.json")));
        var row = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.GetProperty("source").GetString() == "multipleWildcardMessages");
        var validator = new JsonValidator(new Dictionary<string, string> { ["rows.*.quantity"] = "multiple_of:0.3" }, options =>
        {
            ApplyMessages(options.Messages, row.GetProperty("customMessages"));
            foreach (var attribute in row.GetProperty("attributes").EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
        });
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(message => message.GetString()), validator.Validate(row.GetProperty("input")).All());
    }
    [Fact]
    public void JsonArrayKeysAndUnexpectedMessagesMatchPinnedCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-arrays.json")));
        var rows = fixture.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("source").GetString() is "arrayProtectedKeys" or "arrayWildcardMessages" or "arrayProtectedDiagnostics").ToArray();
        Assert.Equal(13, rows.Length);
        foreach (var row in rows)
        {
            var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetString()!);
            var validator = new JsonValidator(rules, options =>
            {
                ApplyMessages(options.Messages, row.GetProperty("templates"));
                if (row.TryGetProperty("customMessages", out var messages)) ApplyMessages(options.Messages, messages);
                if (row.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object)
                    foreach (var attribute in attributes.EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
                if (row.TryGetProperty("values", out var values)) foreach (var field in values.EnumerateObject())
                    options.Values[field.Name] = field.Value.EnumerateObject().ToDictionary(alias => alias.Name, alias => alias.Value.GetString()!);
            });
            var errors = validator.Validate(row.GetProperty("input"));
            Assert.Equal(row.GetProperty("valid").GetBoolean(), errors.Count == 0);
            var normalize = row.TryGetProperty("normalizeLiteralMarkers", out var markers) && markers.GetBoolean();
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(message => message.GetString()), errors.All().Select(message => normalize ? NormalizeLiteralMarkers(message) : message));
        }
    }
    [Fact]
    public void StringableJsonDoesNotInspectPropertiesOrConvertBeforeBail()
    {
        var original = new ObservedStringable("[]");
        var blocked = new FileValidator(new Dictionary<string, string> { ["metadata"] = "bail|array|json" });
        Assert.Equal(1, blocked.Validate(new Dictionary<string, object?> { ["metadata"] = original }).Count);
        Assert.Equal(0, original.Calls);
        var valid = new FileValidator(new Dictionary<string, string> { ["metadata"] = "json|probe" }, options =>
            options.CustomRules["probe"] = new JsonValidationRule(context =>
            {
                Assert.Same(original, context.NativeValue);
                Assert.Equal(JsonValueKind.Null, context.Value.ValueKind);
            }));
        Assert.Empty(valid.Validate(new Dictionary<string, object?> { ["metadata"] = original }).All());
        Assert.Equal(1, original.Calls);
        var blank = new ObservedStringable("");
        Assert.Equal(1, new FileValidator(new Dictionary<string, string> { ["metadata"] = "nullable|json" }).Validate(new Dictionary<string, object?> { ["metadata"] = blank }).Count);
        Assert.Equal(1, blank.Calls);
    }
    [Fact]
    public void NonfiniteProjectionKeepsOriginalNumericValuesForCallbacks()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["number"] = "numeric:strict|probe" }, options =>
            options.CustomRules["probe"] = new JsonValidationRule(context =>
            {
                Assert.True(double.IsNaN(Assert.IsType<double>(context.NativeValue)));
                Assert.Equal(JsonValueKind.String, context.Value.ValueKind);
                Assert.Equal("NaN", context.Value.GetString());
            }));
        Assert.Empty(validator.Validate(new Dictionary<string, object?> { ["number"] = double.NaN }).All());
    }
    private sealed class ObservedStringable(string text)
    {
        public int Calls { get; private set; }
        public string UnsafeProperty => throw new InvalidOperationException("Stringable properties must not be serialized.");
        public override string ToString() { Calls++; return text; }
    }
    [Fact]
    public void TextPredicatesMatchThePinnedFingerprintForEveryUnicodeScalar()
    {
        using var source = typeof(FileValidator).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UnicodeTextProperties")!;
        using var metadata = JsonDocument.Parse(source);
        using var digest = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        Span<byte> flag = stackalloc byte[1];
        var count = 0;
        for (var code = 0; code <= 0x10ffff; code++)
        {
            if (code is >= 0xd800 and <= 0xdfff) continue;
            var text = char.ConvertFromUtf32(code);
            var alpha = JsonValidator.NativeTextError("alpha", text, []) is null;
            flag[0] = (byte)((alpha ? 1 : JsonValidator.NativeTextError("alpha_num", text, []) is null ? 2 : 0)
                | (JsonValidator.NativeTextError("lowercase", text, []) is null ? 0 : 4)
                | (JsonValidator.NativeTextError("uppercase", text, []) is null ? 0 : 8));
            digest.AppendData(flag);
            count++;
        }
        Assert.Equal(metadata.RootElement.GetProperty("scalarCount").GetInt32(), count);
        Assert.Equal(metadata.RootElement.GetProperty("sha256").GetString(), Convert.ToHexStringLower(digest.GetHashAndReset()));
    }
    [Fact]
    public void NativeNonfiniteTextUsesPinnedPhpSpelling()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-text.json")));
        foreach (var row in fixture.RootElement.GetProperty("nonfiniteText").EnumerateArray())
        {
            var value = Native(row.GetProperty("value"));
            Assert.Equal(row.GetProperty("text").GetString(), JsonValidator.NativeNumberText(value));
        }
    }
    [Fact]
    public void JsonUuidParametersMatchTheSamePinnedCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-identifiers.json")));
        var rows = fixture.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("source").GetString() == "nativeUuidParameters").ToArray();
        Assert.Equal(60, rows.Length);
        foreach (var row in rows)
        {
            var validator = new JsonValidator(new Dictionary<string, string> { ["upload"] = row.GetProperty("rules").GetProperty("upload").GetString()! },
                options => ApplyMessages(options.Messages, row.GetProperty("templates")));
            var errors = validator.Validate(row.GetProperty("input"));
            Assert.Equal(row.GetProperty("valid").GetBoolean(), errors.Count == 0);
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(message => message.GetString()), errors.All());
        }
    }
    [Fact]
    public void TypedIpAddressesWorkWithoutInspectingTheirProperties()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["address"] = "ip|ipv4" });
        Assert.Empty(validator.Validate(new Dictionary<string, object?> { ["address"] = System.Net.IPAddress.Loopback }).All());
        Assert.Equal(new[] { "The address field must be a valid IPv4 address." }, validator.Validate(new Dictionary<string, object?> { ["address"] = System.Net.IPAddress.IPv6Loopback }).All());
    }
    private static object[] Declaration(JsonElement value) => value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(item => (object)item.GetString()!).ToArray() : value.GetString()!.Split('|').Cast<object>().ToArray();
    internal static object? Native(JsonElement value) => Native(value, new Dictionary<string, object?>());
    private static object? Native(JsonElement value, Dictionary<string, object?> references) => value.ValueKind switch
    {
        JsonValueKind.Object when value.TryGetProperty("$reference", out var reference) => value.TryGetProperty("$value", out var payload)
            ? references[reference.GetString()!] = Native(payload, references) : references[reference.GetString()!],
        JsonValueKind.Object when value.TryGetProperty("$utf8Bytes", out var bytes) => FixtureByteString(bytes.GetString()!),
        JsonValueKind.Object when value.TryGetProperty("$date", out var date) => DateTimeOffset.Parse(date.GetString()!, System.Globalization.CultureInfo.InvariantCulture),
        JsonValueKind.Object when value.TryGetProperty("$stringable", out var text) => new StringableValue(text.GetString()!),
        JsonValueKind.Object when value.TryGetProperty("$object", out _) => new EmptyObjectValue(),
        JsonValueKind.Object when value.TryGetProperty("$nonFinite", out var number) => number.GetString() switch { "INF" => double.PositiveInfinity, "-INF" => double.NegativeInfinity, _ => double.NaN },
        JsonValueKind.Object when value.TryGetProperty("$float", out var number) => number.GetDouble(),
        JsonValueKind.Object when value.TryGetProperty("$emptyPathFile", out _) => null,
        JsonValueKind.Object when value.TryGetProperty("$file", out _) => new MetadataFile(value.GetProperty("name").GetString()!, value.GetProperty("length").GetInt64()),
        JsonValueKind.Object when value.TryGetProperty("$countable", out var count) => Enumerable.Repeat<object?>(null, count.GetInt32()).ToList(),
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value, references)),
        JsonValueKind.Array => value.EnumerateArray().Select(item => Native(item, references)).ToArray(),
        JsonValueKind.String => value.GetString(), JsonValueKind.Number => value.TryGetInt64(out var integer) ? (object)integer : value.GetDouble(),
        JsonValueKind.True => true, JsonValueKind.False => false, _ => null
    };
    private sealed class FixtureClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private static string FixtureByteString(string hex)
    {
        var bytes = Convert.FromHexString(hex); var result = new StringBuilder(); var offset = 0;
        while (offset < bytes.Length)
        {
            if (Rune.DecodeFromUtf8(bytes.AsSpan(offset), out var rune, out var consumed) == OperationStatus.Done) { result.Append(rune.ToString()); offset += consumed; }
            else { result.Append((char)(0xdc00 + bytes[offset])); offset++; }
        }
        return result.ToString();
    }
    private sealed class EmptyObjectValue
    {
        public override bool Equals(object? other) => other is EmptyObjectValue;
        public override int GetHashCode() => 0;
    }
    private sealed class StringableValue(string text)
    {
        private string Text => text;
        public override string ToString() => text;
        public override bool Equals(object? other) => other is StringableValue value && Arr.ValuesEqual(text, value.Text, strict: false);
        public override int GetHashCode() => 0;
    }
    private sealed class MetadataFile(string filename, long length) : IFormFile
    {
        public string ContentType => "application/octet-stream";
        public string ContentDisposition => "";
        public IHeaderDictionary Headers { get; } = new HeaderDictionary();
        public long Length => length;
        public string Name => "upload";
        public string FileName => filename;
        public Stream OpenReadStream() => throw new InvalidOperationException("Presence checks must not read upload streams.");
        public void CopyTo(Stream target) => throw new NotSupportedException();
        public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
