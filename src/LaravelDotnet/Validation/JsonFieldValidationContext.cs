using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>A custom rule's concrete attribute, value, parameters and current validation data.</summary>
public sealed class JsonFieldValidationContext
{
    private readonly Func<string, string> format;
    private readonly Func<JsonValidator, MessageBag> validateNested;
    private readonly Func<string, string, string?[], string> formatNative;
    internal JsonFieldValidationContext(string attribute, JsonElement value, JsonElement input, string?[] parameters, MessageBag errors,
        Func<string, string> format, Func<JsonValidator, MessageBag> validateNested, bool nullable, object? nativeValue, Func<string, string, string?[], string> formatNative)
    {
        Attribute = attribute;
        Value = value.ValueKind == JsonValueKind.Undefined ? default : value.Clone();
        Input = input.Clone();
        Parameters = Array.AsReadOnly(parameters);
        Errors = errors;
        this.format = format;
        this.validateNested = validateNested;
        IsNullable = nullable;
        NativeValue = nativeValue;
        this.formatNative = formatNative;
    }

    public string Attribute { get; }
    public JsonElement Value { get; }
    public JsonElement Input { get; }
    public IReadOnlyList<string?> Parameters { get; }
    public MessageBag Errors { get; }
    internal object? NativeValue { get; }
    internal void FailNative(string name, string message, params string?[] parameters)
    {
        HasFailed = true;
        Errors.Add(Attribute, formatNative(name, message, parameters));
    }
    internal bool IsNullable { get; }
    internal bool HasFailed { get; private set; }

    internal MessageBag ValidateUsing(JsonValidator validator) => validateNested(validator);
    internal void Forward(MessageBag messages)
    {
        foreach (var message in messages.All())
        {
            HasFailed = true;
            Errors.Add(Attribute, message);
        }
    }

    /// <summary>Returns a dotted or escaped literal field reference, or Undefined when missing.</summary>
    public JsonElement GetValue(string attribute) => JsonValidator.ReadAttribute(Input, attribute);

    /// <summary>Adds a failure for this attribute. The :attribute placeholder uses its concrete display name.</summary>
    public void Fail(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        HasFailed = true;
        Errors.Add(Attribute, format(message));
    }
}
