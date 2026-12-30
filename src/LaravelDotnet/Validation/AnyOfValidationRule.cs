using System.Text.Json;

namespace LaravelDotnet.Validation;

/// <summary>Accepts a value when at least one complete alternative rule set passes.</summary>
public sealed class AnyOfValidationRule
{
    private sealed record Alternative(bool Keyed, Dictionary<string, string> Rules);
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
        alternatives.Add(new(false, new Dictionary<string, string> { ["0"] = rules }));
        return this;
    }

    /// <summary>Adds rules applied to fields inside an associative object value.</summary>
    public AnyOfValidationRule Or(IReadOnlyDictionary<string, string> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var keyed = rules.Keys.Where((key, index) => key != index.ToString(System.Globalization.CultureInfo.InvariantCulture)).Any();
        alternatives.Add(new(keyed, rules.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)));
        return this;
    }

    /// <summary>Snapshots alternatives and compiles their validators. Branch failures stay private to this rule.</summary>
    public JsonValidationRule ToJsonRule(Action<JsonValidationOptions>? configure = null)
    {
        var branches = alternatives.Select(alternative => (alternative.Keyed, Validator: new JsonValidator(alternative.Rules, configure))).ToArray();
        return new JsonValidationRule(context =>
        {
            foreach (var branch in branches)
            {
                var value = context.Value;
                if (branch.Keyed && IsAssociative(value))
                {
                    if (branch.Validator.Validate(value).Count == 0) return;
                }
                else
                {
                    using var wrapped = JsonDocument.Parse("[" + value.GetRawText() + "]");
                    if (branch.Validator.Validate(wrapped.RootElement).Count == 0) return;
                }
            }
            context.Fail("The :attribute field is invalid.");
        }) { MessageName = "any_of" };
    }

    private static bool IsAssociative(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return false;
        var index = 0;
        foreach (var property in value.EnumerateObject())
            if (property.Name != (index++).ToString(System.Globalization.CultureInfo.InvariantCulture)) return true;
        return false;
    }
}
