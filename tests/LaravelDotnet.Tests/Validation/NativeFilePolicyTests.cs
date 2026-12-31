using LaravelDotnet.Validation;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;
using Xunit;
using System.Text.Json;
using System.Globalization;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeFilePolicyTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-file-policy.json"))); var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            yield return [++number, row.GetRawText(), true];
            if (IsJsonValue(row.GetProperty("input"))) yield return [number, row.GetRawText(), false];
        }
    }
    private static bool IsJsonValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().All(property => !property.Name.StartsWith('$') && IsJsonValue(property.Value)),
        JsonValueKind.Array => value.EnumerateArray().All(IsJsonValue), _ => true
    };

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedPolicyObjectsAndNativeComposition(int number, string json, bool native)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var streams = new List<MemoryStream>(); string? mime = null;
        object? Native(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$file", out _))
            {
                var stream = new MemoryStream(Convert.FromBase64String(value.GetProperty("content").GetString()!)); streams.Add(stream); mime = value.GetProperty("mimeType").GetString();
                return new FormFile(stream, 0, value.GetProperty("length").GetInt64(), "file", value.GetProperty("name").GetString()!);
            }
            if (value.ValueKind == JsonValueKind.Object && !value.EnumerateObject().Any(property => property.Name.StartsWith('$'))) return value.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value));
            if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Native).ToArray();
            return FilePresenceValidationTests.Native(value);
        }
        object Rule(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.TryGetProperty("$fileCallback", out _) ? new JsonValidationRule(context =>
        {
            if (context.NativeValue is not IFormFile file || !file.FileName.StartsWith("good", StringComparison.Ordinal)) context.Fail("File callback failed.");
        }) : Builder(value, Rule);
        object[] Rules(JsonElement value) => value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(Rule).ToArray() : value.ValueKind == JsonValueKind.String ? value.GetString()!.Split('|').Cast<object>().ToArray() : [Rule(value)];
        try
        {
            var input = Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
            var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Rules(property.Value));
            var messages = new Dictionary<string, string>(); var attributes = new Dictionary<string, string>();
            var validator = new FileValidator(rules, options =>
            {
                options.MimeTypeGuesser = new FixedMime(mime);
                foreach (var name in new[] { "file", "required", "extensions", "mimes", "mimetypes", "image", "encoding", "regex", "min.file", "max.file", "size.file", "between.file", "min.string", "max.string", "size.string", "between.string", "min.numeric", "min.array", "max.numeric", "max.array" }) options.Messages[name] = "validation." + name;
                if (row.GetProperty("customMessages").ValueKind == JsonValueKind.Object) foreach (var message in row.GetProperty("customMessages").EnumerateObject()) options.Messages[message.Name.Replace("Illuminate\\Validation\\Rules\\ImageFile", typeof(FileValidationRule).FullName!, StringComparison.Ordinal).Replace("Illuminate\\Validation\\Rules\\File", typeof(FileValidationRule).FullName!, StringComparison.Ordinal)] = message.Value.GetString()!;
                if (row.GetProperty("attributes").ValueKind == JsonValueKind.Object) foreach (var attribute in row.GetProperty("attributes").EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
                foreach (var pair in options.Messages) messages[pair.Key] = pair.Value;
                foreach (var pair in options.Attributes) attributes[pair.Key] = pair.Value;
            });
            MessageBag Validate()
            {
                if (native) return validator.Validate(input);
                var callbacks = new Dictionary<string, JsonValidationRule>(); var next = 0;
                var declarations = rules.ToDictionary(pair => pair.Key, pair => string.Join('|', pair.Value.Select(rule =>
                {
                    if (rule is string token) return token;
                    var name = "file_policy_" + next++; callbacks.Add(name, rule is FileValidationRule policy ? policy.ToJsonRule() : (JsonValidationRule)rule); return name;
                })));
                return new JsonValidator(declarations, options =>
                {
                    foreach (var pair in callbacks) options.CustomRules[pair.Key] = pair.Value;
                    foreach (var pair in messages) options.Messages[pair.Key] = pair.Value;
                    foreach (var pair in attributes) options.Attributes[pair.Key] = pair.Value;
                }).Validate(row.GetProperty("input"));
            }
            if (row.TryGetProperty("runtimeError", out var error))
            {
                if (error.GetProperty("class").GetString() == "InvalidArgumentException") Assert.Equal(error.GetProperty("message").GetString(), Assert.Throws<ArgumentException>(() => Validate()).Message);
                else if (error.GetProperty("message").GetString()!.StartsWith("mb_check_encoding():", StringComparison.Ordinal)) Assert.Equal("Encoding validation expects a file, string, scalar or array value.", Assert.Throws<ArgumentException>(() => Validate()).Message);
                else Assert.Throws<InvalidOperationException>(() => Validate());
                return;
            }
            var errors = Validate();
            Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Native file policy case {number}: {json}");
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
            NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errorMap")), errors.ToDictionary());
        }
        finally { foreach (var stream in streams) stream.Dispose(); }
    }

    private static FileValidationRule Builder(JsonElement descriptor, Func<JsonElement, object> rule)
    {
        var state = descriptor.GetProperty("$filePolicy"); var additional = state.GetProperty("customRules").EnumerateArray().ToArray();
        var policy = (state.GetProperty("image").GetBoolean() ? Rule.ImageFile(additional[0].GetString() == "image:allow_svg") : Rule.File()).Types(state.GetProperty("allowedMimetypes").EnumerateArray().Select(value => value.GetString()!).ToArray()).Extensions(state.GetProperty("allowedExtensions").EnumerateArray().Select(value => value.GetString()!).ToArray()).Encoding(state.GetProperty("encoding").GetString());
        foreach (var (name, flag) in new[] { ("minimumFileSize", "minimumFloat"), ("maximumFileSize", "maximumFloat") }) if (state.GetProperty(name).ValueKind != JsonValueKind.Null)
        {
            var value = state.GetProperty(name).GetDecimal(); var text = state.GetProperty(flag).GetBoolean() && value == decimal.Truncate(value) ? value.ToString(CultureInfo.InvariantCulture) + "kb" : null;
            if (name == "minimumFileSize") { if (text is null) policy.Min(value); else policy.Min(text); }
            else { if (text is null) policy.Max(value); else policy.Max(text); }
        }
        if (state.GetProperty("image").GetBoolean()) additional = additional.Skip(1).ToArray();
        return policy.Rules(additional.Select(rule).ToArray());
    }

    private sealed class FixedMime(string? value) : IFileMimeTypeGuesser { public string? GuessMimeType(Stream stream) => value; }
    [Fact]
    public void DirectPoliciesComposeWithAlternativesAndKeepUploadOwnership()
    {
        using var stream = new MemoryStream("original"u8.ToArray()); var file = new FormFile(stream, 0, 8, "document", "note.txt");
        var policy = new FileValidationRule().Extensions("txt").Max(1);
        var validator = new FileValidator(new Dictionary<string, object[]> { ["document"] = ["required", new AnyOfValidationRule("integer").Or(policy)] });
        policy.Extensions("jpg");
        Assert.Same(file, validator.Safe(new Dictionary<string, object?> { ["document"] = file }).Input("document"));
        Assert.Single(validator.Validate(new Dictionary<string, object?> { ["document"] = "invalid" }).All());
        Assert.True(stream.CanRead); Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void RequiredConvenienceGuardsAndSourceOptionalPolicyObjectsRemainDistinct()
    {
        var optional = new FileValidator(new Dictionary<string, object[]> { ["document"] = [new FileValidationRule().Rules("required")] });
        Assert.Equal(0, optional.Validate(new Dictionary<string, object?>()).Count);
        var required = new FileValidator(new Dictionary<string, object[]> { ["document"] = [new FileValidationRule().Required()] });
        Assert.Equal("The document field is required.", Assert.Single(required.Validate(new Dictionary<string, object?>()).All()));
        var sometimes = new FileValidator(new Dictionary<string, object[]> { ["document"] = [new FileValidationRule().Required().Sometimes()] });
        Assert.Equal(0, sometimes.Validate(new Dictionary<string, object?>()).Count);
    }

    [Fact]
    public void ConfiguredPoliciesInheritNativeCallbacksAndUseOuterClassOverrides()
    {
        var callbacks = 0; var after = 0;
        var snapshot = new FileValidationRule().Extensions("txt").Rules("inspect").ToJsonRule(options => options.After.Add(_ => after++));
        var validator = new FileValidator(new Dictionary<string, object[]> { ["document"] = [snapshot] }, options =>
        {
            options.CustomRules["inspect"] = new JsonValidationRule(context => { callbacks++; Assert.IsAssignableFrom<IFormFile>(context.NativeValue); Assert.Equal(42, context.GetNativeValue("account")); });
            options.Messages["document." + typeof(FileValidationRule).FullName] = "Invalid :attribute.";
        });
        using var stream = new MemoryStream([1]); var file = new FormFile(stream, 0, 1, "document", "bad.jpg");
        Assert.Equal("Invalid document.", Assert.Single(validator.Validate(new Dictionary<string, object?> { ["document"] = file, ["account"] = 42 }).All()));
        Assert.Equal(1, callbacks); Assert.Equal(1, after);
    }

    [Fact]
    public void RegisteredPoliciesSnapshotChildOptionsAndKeepExclusionsInsideTheChild()
    {
        using var stream = new MemoryStream("abc"u8.ToArray()); var file = new FormFile(stream, 0, 3, "document", "good.txt");
        JsonValidationOptions? captured = null; var configured = 0; var callbacks = 0;
        var policy = new FileValidationRule().Extensions("txt").Rules("inspect", "exclude");
        var snapshot = policy.ToJsonRule(options =>
        {
            configured++; captured = options;
            options.CustomRules["inspect"] = new JsonValidationRule(context => { callbacks++; Assert.Same(file, context.NativeValue); Assert.Equal(42, context.GetNativeValue("account")); });
        });
        captured!.CustomRules.Clear(); policy.Max(0).Extensions("png");
        var validator = new FileValidator(new Dictionary<string, object[]> { ["document"] = [snapshot] });
        Assert.Same(file, validator.Safe(new Dictionary<string, object?> { ["document"] = file, ["account"] = 42 }).Input("document"));
        Assert.Equal(1, configured); Assert.Equal(1, callbacks); Assert.True(stream.CanRead); Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void JsonRegistrationRetainsNullableAndAdditionalRuleSemantics()
    {
        var rule = new FileValidationRule().Rules("nullable").ToJsonRule();
        var validator = new JsonValidator(new Dictionary<string, string> { ["document"] = "policy" }, options => options.CustomRules["policy"] = rule);
        using var empty = JsonDocument.Parse("{\"document\":null}"); Assert.Equal(0, validator.Validate(empty.RootElement).Count);
        using var text = JsonDocument.Parse("{\"document\":\"abc\"}"); Assert.Single(validator.Validate(text.RootElement).All());
        var required = new JsonValidator(new Dictionary<string, string> { ["document"] = "policy" }, options => options.CustomRules["policy"] = new FileValidationRule().Required().ToJsonRule());
        using var missing = JsonDocument.Parse("{}"); Assert.Equal("The document field is required.", Assert.Single(required.Validate(missing.RootElement).All()));
    }

    [Fact]
    public void NestedDatabaseConstraintsSnapshotAndReceiveThePerCallVerifier()
    {
        using var stream = new MemoryStream([1]); var file = new FormFile(stream, 0, 1, "document", "note.txt");
        var database = new ExistsRule("uploads", "path"); var snapshot = new FileValidationRule().Rules(database).ToJsonRule(); database.Where("active", false);
        var verifier = new Presence(file); var validator = new FileValidator(new Dictionary<string, object[]> { ["document"] = [snapshot] });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["document"] = file }, verifier).Count); Assert.Equal(1, verifier.Calls);
    }

    private sealed class Presence(IFormFile expected) : IPresenceVerifier
    {
        public int Calls { get; private set; }
        public long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null)
        { Calls++; Assert.Same(expected, value); Assert.Equal("uploads", collection); Assert.Equal("path", column); Assert.Empty(extra!); return 1; }
        public long GetMultiCount<T>(string collection, string column, IEnumerable<T> values, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) => throw new InvalidOperationException("Unexpected multi-count.");
    }
}
