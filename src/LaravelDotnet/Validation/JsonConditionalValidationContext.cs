using System.Text.Json;

namespace LaravelDotnet.Validation;

/// <summary>The original input and concrete item supplied to a conditional-rule predicate.</summary>
public sealed class JsonConditionalValidationContext
{
    internal JsonConditionalValidationContext(JsonElement input, JsonElement item, JsonElement value, string attribute)
    {
        Input = input;
        Item = item;
        Value = value;
        Attribute = attribute;
    }

    public JsonElement Input { get; }
    /// <summary>The parent for a nested attribute, or the value itself for a terminal wildcard or root attribute.</summary>
    public JsonElement Item { get; }
    public JsonElement Value { get; }
    public string Attribute { get; }
    public JsonElement GetValue(string attribute) => JsonValidator.ReadAttribute(Input, attribute);
}
