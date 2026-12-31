using System.Text.Json;

namespace LaravelDotnet.Validation;

/// <summary>Accepts a value when at least one complete alternative rule set passes.</summary>
public sealed class AnyOfValidationRule : INativeValidationRule
{
    private sealed record Alternative(bool Keyed, Dictionary<string, object[]> Rules);
    private readonly List<Alternative> alternatives = [];

    public AnyOfValidationRule(params string[] alternatives)
    {
        ArgumentNullException.ThrowIfNull(alternatives);
        foreach (var rules in alternatives) Or(rules);
    }

    /// <summary>Adds rules applied to the entire field value.</summary>
    public AnyOfValidationRule Or(string rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        alternatives.Add(new(false, new Dictionary<string, object[]> { ["0"] = rules.Split('|').Cast<object>().ToArray() }));
        return this;
    }

    /// <summary>Adds rules applied to fields inside an associative object value.</summary>
    public AnyOfValidationRule Or(IReadOnlyDictionary<string, string> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return Or(rules.ToDictionary(pair => pair.Key, pair => pair.Value.Split('|').Cast<object>().ToArray(), StringComparer.Ordinal));
    }

    /// <summary>Adds an ordered scalar rule array, retaining callback and nested policy objects.</summary>
    public AnyOfValidationRule Or(params object[] rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        alternatives.Add(new(false, new Dictionary<string, object[]> { ["0"] = (object[])rules.Clone() }));
        return this;
    }

    /// <summary>Adds native or callback constraints for fields of an associative value.</summary>
    public AnyOfValidationRule Or(IReadOnlyDictionary<string, object[]> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var keyed = rules.Keys.Where((key, index) => key != index.ToString(System.Globalization.CultureInfo.InvariantCulture)).Any();
        if (rules.Values.Any(value => value is null)) throw new ArgumentException("Alternative field constraints must not be null.", nameof(rules));
        alternatives.Add(new(keyed, keyed ? rules.ToDictionary(pair => pair.Key, pair => (object[])pair.Value.Clone(), StringComparer.Ordinal)
            : new Dictionary<string, object[]> { ["0"] = rules.Values.SelectMany(value => value).ToArray() }));
        return this;
    }

    /// <summary>Snapshots alternatives and compiles their validators. Branch failures stay private to this rule.</summary>
    public JsonValidationRule ToJsonRule(Action<JsonValidationOptions>? configure = null)
    {
        var snapshot = alternatives.Select(alternative =>
        {
            var declarations = alternative.Rules.ToDictionary(pair => pair.Key, pair => NativeValidationDeclarations.Capture(pair.Value), StringComparer.Ordinal);
            var callbacks = new Dictionary<string, JsonValidationRule>(); var databases = new Dictionary<string, DatabaseValidationRule>(); var next = 0;
            var tokens = declarations.ToDictionary(pair => pair.Key, pair => pair.Value.Select(rule =>
            {
                if (rule is not (JsonValidationRule or DatabaseValidationRule)) return rule;
                var name = "alternative_rule_" + (next++).ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (rule is JsonValidationRule callback) callbacks.Add(name, callback); else databases.Add(name, (DatabaseValidationRule)rule);
                return (object)name;
            }).ToArray(), StringComparer.Ordinal);
            var configuration = new JsonValidator(declarations.ToDictionary(pair => pair.Key, _ => "string", StringComparer.Ordinal), options =>
            {
                foreach (var pair in callbacks) options.CustomRules[pair.Key] = pair.Value;
                foreach (var pair in databases) options.DatabaseRules[pair.Key] = pair.Value;
                configure?.Invoke(options);
            });
            return (alternative.Keyed, Declarations: declarations, Tokens: tokens, Configuration: configuration);
        }).ToArray();
        var branches = new Lazy<(bool Keyed, JsonValidator Validator)[]>(() => snapshot.Select(branch =>
            (branch.Keyed, branch.Configuration.CombineNativeFields(branch.Tokens.Select((pair, index) => branch.Configuration.SelectField(index)
                .WithRuleTokens(pair.Value.Select(rule => rule.ToString()!).ToArray()))))).ToArray());
        return new JsonValidationRule(context =>
        {
            foreach (var branch in branches.Value)
            {
                var value = context.Value;
                if (branch.Keyed && IsAssociative(value))
                {
                    if (context.ValidateJsonBranch!(branch.Validator, value).Count == 0) return;
                }
                else
                {
                    using var wrapped = JsonDocument.Parse("[" + value.GetRawText() + "]");
                    if (context.ValidateJsonBranch!(branch.Validator, wrapped.RootElement).Count == 0) return;
                }
            }
            context.Fail("The :attribute field is invalid.");
        })
        {
            MessageName = "any_of",
            AsyncValidate = async (context, token) =>
            {
                foreach (var branch in branches.Value)
                {
                    token.ThrowIfCancellationRequested();
                    if (branch.Keyed && IsAssociative(context.Value))
                    {
                        if ((await context.ValidateJsonBranchAsync!(branch.Validator, context.Value, token).ConfigureAwait(false)).Count == 0) return;
                    }
                    else
                    {
                        using var wrapped = JsonDocument.Parse("[" + context.Value.GetRawText() + "]");
                        if ((await context.ValidateJsonBranchAsync!(branch.Validator, wrapped.RootElement, token).ConfigureAwait(false)).Count == 0) return;
                    }
                }
                context.Fail("The :attribute field is invalid.");
            },
            BindNative = compiler =>
            {
                var nativeBranches = snapshot.Select(branch =>
                {
                    var parts = branch.Declarations.Select((pair, index) => compiler(pair.Value, branch.Configuration.SelectField(index))).ToArray();
                    return (branch.Keyed, Validator: (parts.FirstOrDefault() ?? branch.Configuration).CombineNativeFields(parts));
                }).ToArray();
                return new JsonValidationRule(context =>
                {
                    foreach (var branch in nativeBranches)
                    {
                        var value = FilePolicy.NativePlain(context.NativeValue);
                        var entries = LaravelDotnet.Support.Arr.Accessible(value) ? LaravelDotnet.Support.Arr.Entries(value!).ToArray() : [];
                        var associative = entries.Where((entry, index) => entry.Key != index.ToString(System.Globalization.CultureInfo.InvariantCulture)).Any();
                        IReadOnlyDictionary<string, object?> input = branch.Keyed && associative
                            ? entries.ToDictionary(entry => entry.Key, entry => entry.Value)
                            : new Dictionary<string, object?> { ["0"] = context.NativeValue };
                        if (context.ValidateNativeBranch!(branch.Validator, input).Count == 0) return;
                    }
                    context.Fail("The :attribute field is invalid.");
                })
                {
                    MessageName = "any_of", NativeMessageClass = typeof(AnyOfValidationRule).FullName,
                    AsyncValidate = async (context, token) =>
                    {
                        foreach (var branch in nativeBranches)
                        {
                            token.ThrowIfCancellationRequested();
                            var value = FilePolicy.NativePlain(context.NativeValue);
                            var entries = LaravelDotnet.Support.Arr.Accessible(value) ? LaravelDotnet.Support.Arr.Entries(value!).ToArray() : [];
                            var associative = entries.Where((entry, index) => entry.Key != index.ToString(System.Globalization.CultureInfo.InvariantCulture)).Any();
                            IReadOnlyDictionary<string, object?> input = branch.Keyed && associative
                                ? entries.ToDictionary(entry => entry.Key, entry => entry.Value)
                                : new Dictionary<string, object?> { ["0"] = context.NativeValue };
                            if ((await context.ValidateNativeBranchAsync!(branch.Validator, input, token).ConfigureAwait(false)).Count == 0) return;
                        }
                        context.Fail("The :attribute field is invalid.");
                    }
                };
            }
        };
    }

    private static bool IsAssociative(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return false;
        var index = 0;
        foreach (var property in value.EnumerateObject())
            if (property.Name != (index++).ToString(System.Globalization.CultureInfo.InvariantCulture)) return true;
        return false;
    }

    JsonValidationRule INativeValidationRule.SnapshotNativeRule() => ToJsonRule();
}
