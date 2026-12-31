namespace LaravelDotnet.Validation;

/// <summary>Configures validation execution. A validator snapshots these options at construction.</summary>
public sealed class JsonValidationOptions
{
    internal Func<object, string>? NativeDatabaseStringValue { get; set; }
    internal IDictionary<string, string> NativeDateFormats { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
    internal ISet<string> NativeBooleanAttributes { get; } = new HashSet<string>(StringComparer.Ordinal);
    internal ISet<string> NativeNumericAttributes { get; } = new HashSet<string>(StringComparer.Ordinal);
    internal ISet<string> NativePrunableArrayAttributes { get; } = new HashSet<string>(StringComparer.Ordinal);
    internal ISet<string> NativeArrayAttributes { get; } = new HashSet<string>(StringComparer.Ordinal);
    /// <summary>Stops processing further fields after the first field with errors.</summary>
    public bool StopOnFirstFailure { get; set; }

    private TimeProvider clock = TimeProvider.System;
    /// <summary>Clock used for relative dates. Each validation run reads it once on first date use.</summary>
    public TimeProvider Clock { get => clock; set { clock = value; ClockConfigured = true; } }
    internal bool ClockConfigured { get; private set; }

    private TimeZoneInfo timeZone = TimeZoneInfo.Utc;
    /// <summary>Default timezone for date parsing and relative calendar boundaries.</summary>
    public TimeZoneInfo TimeZone { get => timeZone; set { timeZone = value; TimeZoneConfigured = true; } }
    internal bool TimeZoneConfigured { get; private set; }

    /// <summary>The database counter used by exists and unique. Endpoints can resolve a scoped verifier when omitted.</summary>
    public IPresenceVerifier? PresenceVerifier { get; set; }
    /// <summary>Checks the selected guard's current password. Endpoints resolve a scoped verifier when omitted.</summary>
    public ICurrentPasswordVerifier? CurrentPasswordVerifier { get; set; }

    /// <summary>Callbacks run in registration order after field rules and exclusions, even when rules fail.</summary>
    public IList<Action<JsonValidationContext>> After { get; } = new List<Action<JsonValidationContext>>();
    /// <summary>Awaited sequentially after synchronous after callbacks. Receives the run's cancellation token.</summary>
    public IList<Func<JsonValidationContext, CancellationToken, ValueTask>> AfterAsync { get; } = new List<Func<JsonValidationContext, CancellationToken, ValueTask>>();

    /// <summary>Application rules usable by name in pipe-delimited declarations.</summary>
    public IDictionary<string, JsonValidationRule> CustomRules { get; } = new Dictionary<string, JsonValidationRule>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Fluent database rules usable by name in declarations. Builders are snapshotted at construction.</summary>
    public IDictionary<string, DatabaseValidationRule> DatabaseRules { get; } = new Dictionary<string, DatabaseValidationRule>(StringComparer.OrdinalIgnoreCase);

    /// <summary>A/AAAA lookup adapter for active_url, receiving the parsed host with an appended dot.</summary>
    public Func<string, bool>? ActiveUrlResolver { get; set; }

    /// <summary>Application DNS resolver used by email:dns. No network lookups occur without this adapter.</summary>
    public Func<string, EmailDnsQuery, EmailDnsResponse>? EmailDnsResolver { get; set; }

    /// <summary>Named email validation strategies, used in email:strategy declarations after the common guards.</summary>
    public IDictionary<string, Func<string, bool>> EmailValidators { get; } = new Dictionary<string, Func<string, bool>>(StringComparer.Ordinal);

    /// <summary>Inline messages keyed by attribute.rule, rule, or attribute. Size variants use a .string/.numeric/.array suffix.</summary>
    public IDictionary<string, string> Messages { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Display labels keyed by concrete or wildcard attribute paths.</summary>
    public IDictionary<string, string> Attributes { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Display-value aliases for concrete attributes, keyed by scalar PHP-style array keys.</summary>
    public IDictionary<string, IReadOnlyDictionary<string, string>> Values { get; } = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

    /// <summary>Custom replacements after common placeholders and before built-in rule replacements.</summary>
    public IDictionary<string, Func<JsonValidationMessageContext, string>> Replacers { get; } = new Dictionary<string, Func<JsonValidationMessageContext, string>>(StringComparer.OrdinalIgnoreCase);

    internal sealed record ConditionalRegistration(string[] Attributes, string Rules, Func<JsonConditionalValidationContext, bool> Predicate);
    internal List<ConditionalRegistration> Conditions { get; } = [];

    /// <summary>Appends rules when the predicate matches the current input or wildcard item.</summary>
    public JsonValidationOptions Sometimes(string attribute, string rules, Func<JsonConditionalValidationContext, bool> predicate) =>
        Sometimes([attribute], rules, predicate);

    /// <summary>Appends the same conditional rules to each supplied attribute pattern.</summary>
    public JsonValidationOptions Sometimes(IEnumerable<string> attributes, string rules, Func<JsonConditionalValidationContext, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(predicate);
        var names = attributes.ToArray();
        if (names.Any(name => name is null)) throw new ArgumentException("Conditional attribute names must not be null.", nameof(attributes));
        Conditions.Add(new(names, rules, predicate));
        return this;
    }
}
