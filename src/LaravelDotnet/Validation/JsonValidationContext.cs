using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>A single validation run's input and mutable error bag, supplied to after callbacks.</summary>
public sealed class JsonValidationContext
{
    private readonly Action<JsonValidationRule> applyFieldRule;
    internal JsonValidationContext(JsonElement input, MessageBag errors, Action<JsonValidationRule> applyFieldRule)
    {
        Input = input.Clone();
        Errors = errors;
        this.applyFieldRule = applyFieldRule;
    }

    internal void ApplyToField(JsonValidationRule rule) => applyFieldRule(rule);

    /// <summary>A detached snapshot of the input after exclusion processing.</summary>
    public JsonElement Input { get; }

    /// <summary>Field errors collected so far. Callbacks may add or remove errors.</summary>
    public MessageBag Errors { get; }
}
