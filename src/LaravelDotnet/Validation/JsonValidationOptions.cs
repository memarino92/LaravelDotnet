namespace LaravelDotnet.Validation;

/// <summary>Configures validation execution. A validator snapshots these options at construction.</summary>
public sealed class JsonValidationOptions
{
    /// <summary>Stops processing further fields after the first field with errors.</summary>
    public bool StopOnFirstFailure { get; set; }

    /// <summary>Callbacks run in registration order after field rules and exclusions, even when rules fail.</summary>
    public IList<Action<JsonValidationContext>> After { get; } = new List<Action<JsonValidationContext>>();

    /// <summary>Application rules usable by name in pipe-delimited declarations.</summary>
    public IDictionary<string, JsonValidationRule> CustomRules { get; } = new Dictionary<string, JsonValidationRule>(StringComparer.OrdinalIgnoreCase);
}
