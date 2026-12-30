using System.Text.Json;

namespace LaravelDotnet.Validation;

/// <summary>A message after common placeholders, before the rule-specific replacer.</summary>
public sealed class JsonValidationMessageContext
{
    private readonly Func<string, string> displayAttribute;
    private readonly Func<string, object?, string> displayValue;

    internal JsonValidationMessageContext(string message, string rule, string attribute, JsonElement input, JsonElement value,
        string?[] parameters, Func<string, string> displayAttribute, Func<string, object?, string> displayValue)
    {
        Message = message;
        Rule = rule;
        Attribute = attribute;
        Input = input.Clone();
        Value = value.ValueKind == JsonValueKind.Undefined ? default : value.Clone();
        Parameters = Array.AsReadOnly(parameters);
        this.displayAttribute = displayAttribute;
        this.displayValue = displayValue;
    }

    public string Message { get; }
    public string Rule { get; }
    public string Attribute { get; }
    public JsonElement Input { get; }
    public JsonElement Value { get; }
    public IReadOnlyList<string?> Parameters { get; }
    public string GetDisplayableAttribute(string attribute) => displayAttribute(attribute);
    public string GetDisplayableValue(string attribute, object? value) => displayValue(attribute, value);
    public JsonElement GetValue(string attribute) => attribute == Attribute ? Value : JsonValidator.ReadAttribute(Input, attribute);
}
