namespace LaravelDotnet.Validation;

/// <summary>Composes the supported Laravel email syntax validation modes.</summary>
public sealed class EmailValidationRule : INativeValidationRule
{
    private static object? defaultPolicy;
    public static EmailValidationRule Default() => Volatile.Read(ref defaultPolicy) switch
    {
        Func<EmailValidationRule?> factory => factory() ?? new(),
        EmailValidationRule policy => policy,
        _ => new()
    };
    public static EmailValidationRule Defaults() => Default();
    public static void Defaults(EmailValidationRule policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        Volatile.Write(ref defaultPolicy, policy);
    }
    public static void Defaults(Func<EmailValidationRule?> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Volatile.Write(ref defaultPolicy, factory);
    }
    public static void ResetDefaults() => Volatile.Write(ref defaultPolicy, null);

    private readonly List<string> additionalRules = [];
    /// <summary>Appends ordinary declarations or registered application rule names.</summary>
    public EmailValidationRule Rules(params string[] rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (rules.Any(rule => rule is null)) throw new ArgumentException("Additional email rules must not be null.", nameof(rules));
        additionalRules.AddRange(rules);
        return this;
    }

    private Func<string, EmailDnsQuery, EmailDnsResponse>? dnsResolver;
    public EmailValidationRule ValidateMxRecord(Func<string, EmailDnsQuery, EmailDnsResponse> resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        dnsResolver = resolver;
        return this;
    }
    private bool rfc, strict, filter, unicodeFilter, spoof;
    public EmailValidationRule PreventSpoofing() { spoof = true; return this; }
    public EmailValidationRule RfcCompliant(bool strict = false)
    {
        if (strict) this.strict = true; else rfc = true;
        return this;
    }
    public EmailValidationRule Strict() => RfcCompliant(strict: true);
    public EmailValidationRule WithNativeValidation(bool allowUnicode = false)
    {
        if (allowUnicode) unicodeFilter = true; else filter = true;
        return this;
    }
    public EmailValidationRule When(bool condition, Action<EmailValidationRule> callback, Action<EmailValidationRule>? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (condition) callback(this); else fallback?.Invoke(this);
        return this;
    }
    public EmailValidationRule Unless(bool condition, Action<EmailValidationRule> callback, Action<EmailValidationRule>? fallback = null) => When(!condition, callback, fallback);
    private string[] Modes() => new[] { rfc ? "rfc" : null, strict ? "strict" : null, dnsResolver is not null ? "dns" : null, spoof ? "spoof" : null, filter ? "filter" : null, unicodeFilter ? "filter_unicode" : null }
        .OfType<string>().ToArray();
    public bool Passes(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (additionalRules.Count == 0) return EmailSyntax.Check(value, Modes(), dnsResolver: dnsResolver);
        if (value.AsSpan().Trim(" \t\n\r\0\v").IsEmpty && !EmailSyntax.Check(value, Modes(), dnsResolver: dnsResolver)) return false;
        using var input = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { email = value }));
        return Compile().Validate(input.RootElement).Count == 0;
    }
    private JsonValidator Compile(Action<JsonValidationOptions>? configure = null, bool additional = true)
    {
        var resolver = dnsResolver;
        var declarations = new[] { EmailDeclaration() }.Concat(additionalRules).ToArray();
        var child = new JsonValidator(new Dictionary<string, string> { ["email"] = declarations[0] }, options =>
        {
            options.EmailDnsResolver = resolver;
            configure?.Invoke(options);
        });
        return additional ? child.WithRuleTokens(declarations) : child;
    }
    public JsonValidationRule ToJsonRule(Action<JsonValidationOptions>? configure = null)
    {
        var declarations = new object[] { EmailDeclaration() }.Concat(additionalRules).ToArray();
        var child = Compile(configure, additional: false);
        var jsonChild = new Lazy<JsonValidator>(() => child.WithRuleTokens(declarations.Cast<string>().ToArray()));
        return new JsonValidationRule(context => context.Forward(context.ValidateUsing(jsonChild.Value)))
        {
            MessageName = "email",
            AsyncValidate = async (context, token) => context.Forward(await context.ValidateUsingAsync(jsonChild.Value, token).ConfigureAwait(false)),
            BindNative = compiler =>
            {
                var nativeChild = compiler(declarations, child).WithNativeProtectedAttributes();
                return new JsonValidationRule(context => context.ForwardNativeClass(context.ValidateUsing(nativeChild), "email", typeof(EmailValidationRule).FullName!))
                {
                    MessageName = "email",
                    AsyncValidate = async (context, token) => context.ForwardNativeClass(await context.ValidateUsingAsync(nativeChild, token).ConfigureAwait(false), "email", typeof(EmailValidationRule).FullName!)
                };
            }
        };
    }
    JsonValidationRule INativeValidationRule.SnapshotNativeRule() => ToJsonRule();
    private string EmailDeclaration() => Modes() is { Length: > 0 } modes ? "email:" + string.Join(',', modes) : "email";
    public override string ToString()
    {
        var declaration = EmailDeclaration();
        return string.Join('|', new[] { declaration }.Concat(additionalRules));
    }
}
