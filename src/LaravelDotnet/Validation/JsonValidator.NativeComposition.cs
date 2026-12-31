namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private readonly (IReadOnlyDictionary<string, object?> Schema, NativeValidationServices Services)? nativeCompilation;
    internal JsonValidator WithNativeCompilation(IReadOnlyDictionary<string, object?> schema, NativeValidationServices services) => new(this, schema, services);
    private JsonValidator(JsonValidator source, IReadOnlyDictionary<string, object?> schema, NativeValidationServices services) : this(source)
    { nativeCompilation = (schema.ToDictionary(pair => NativeRuleCompilation.ProtectAttribute(pair.Key), pair => NativeRuleCompilation.Capture(pair.Value), StringComparer.Ordinal), services); }
    private JsonValidator CompileNativeInput(object input)
    {
        var configuration = nativeCompilation!.Value;
        var plan = new NativeRuleCompilation(NativeRuleCompilation.ProtectData(input)!).Compile(configuration.Schema);
        var parts = plan.Rules.Select(pair => WithFieldPath(NativeRuleCompilation.RestoreAttribute(pair.Key))
            .WithNativePolicy(pair.Value.Select(NativeCompiledRules.RuntimeRule).ToArray(), configuration.Services).WithNativeBinding(NativeRuleCompilation.RestoreAttribute(plan.Binding(pair.Key)))).ToArray();
        return (parts.FirstOrDefault() ?? this).CombineNativeFields(parts);
    }
    private JsonValidator WithNativeBinding(string attribute) => new(this, ParsePath(attribute));
    private JsonValidator(JsonValidator source, Segment[] binding) : this(source)
    { fields = [source.fields.Single() with { Rules = source.fields.Single().Rules.Select(check => check with { NativeBindingPath = binding }).ToArray() }]; }

    internal JsonValidator WithNativePolicy(object[] declarations, NativeValidationServices parent) => new(this, declarations, parent);
    internal JsonValidator WithRuleTokens(string[] declarations) => new(this, declarations);
    internal JsonValidator WithNativeProtectedAttributes() => new(this, nativeProtectedAttributes: true);
    internal JsonValidator CombineNativeFields(IEnumerable<JsonValidator> parts) => new(this, parts);
    internal JsonValidator SelectField(int index) => new(this, index);
    internal JsonValidator WithFieldPath(string attribute) => new(this, attribute);
    private JsonValidator(JsonValidator source, string attribute) : this(source) { fields = [(source.fields.SingleOrDefault() ?? new Field([], [], false)) with { Path = ParsePath(attribute) }]; }
    private JsonValidator(JsonValidator source, int index) : this(source) { fields = [source.fields[index]]; }
    private JsonValidator(JsonValidator source, IEnumerable<JsonValidator> parts) : this(source) { fields = parts.SelectMany(part => part.fields).ToArray(); }
    private JsonValidator(JsonValidator source, bool nativeProtectedAttributes) : this(source) { this.nativeProtectedAttributes = nativeProtectedAttributes; }

    private JsonValidator(JsonValidator source)
    {
        fields = source.fields; conditions = source.conditions;
        nativeCustomRules = source.nativeCustomRules; nativeDatabaseRules = source.nativeDatabaseRules;
        nativeEmailValidators = source.nativeEmailValidators; nativeEmailDnsResolver = source.nativeEmailDnsResolver;
        activeUrlResolver = source.activeUrlResolver; nativeConditions = source.nativeConditions;
        nativeProtectedAttributes = source.nativeProtectedAttributes;
        stopOnFirstFailure = source.stopOnFirstFailure;
        clockConfigured = source.clockConfigured; clock = source.clock;
        timeZoneConfigured = source.timeZoneConfigured; timeZone = source.timeZone;
        presenceVerifier = source.presenceVerifier; nativeDatabaseStringValue = source.nativeDatabaseStringValue;
        currentPasswordVerifier = source.currentPasswordVerifier;
        after = source.after; afterAsync = source.afterAsync; messages = source.messages;
    }

    private JsonValidator(JsonValidator source, string[] declarations) : this(source)
    {
        fields = [source.fields.Single() with
        {
            Rules = declarations.Where(token => !string.IsNullOrWhiteSpace(token)).Select(token => ParseRule(token, nativeCustomRules, nativeDatabaseRules, nativeEmailValidators, nativeEmailDnsResolver)).ToArray(),
            ConvertsBoolean = declarations.Contains("boolean", StringComparer.Ordinal)
        }];
    }

    private JsonValidator(JsonValidator source, object[] declarations, NativeValidationServices parent) : this(source)
    {
        static IReadOnlyDictionary<string, T> Merge<T>(IReadOnlyDictionary<string, T> inherited, IReadOnlyDictionary<string, T> local)
        {
            var values = inherited.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            foreach (var pair in local) values[pair.Key] = pair.Value;
            return values;
        }
        nativeCustomRules = Merge(parent.CustomRules, source.nativeCustomRules);
        nativeDatabaseRules = Merge(parent.DatabaseRules, source.nativeDatabaseRules);
        nativeEmailValidators = Merge(parent.EmailValidators, source.nativeEmailValidators);
        nativeEmailDnsResolver = source.nativeEmailDnsResolver ?? parent.EmailDnsResolver;
        activeUrlResolver = source.activeUrlResolver ?? parent.ActiveUrlResolver;
        nativeConditions = source.nativeConditions;
        FilePolicy Policy(object[] values, bool splitStrings = false) => new(values, parent.MimeTypeGuesser, parent.DimensionsReader,
            nativeCustomRules, activeUrlResolver, nativeEmailValidators, nativeEmailDnsResolver, splitStrings, nativeDatabaseRules, parent.EmailFileStringValue);
        static Field FieldFor(Segment[] path, FilePolicy policy) => new(path, [new Check(Rule.Custom, Custom: policy.CreateRule(), Name: "native_composite", Parameters: [])],
            policy.ConvertsBoolean, policy.Numeric, policy.Array, policy.DateFormatDeclaration is { } format ? new DateFormatRule(format) : null, policy.PrunesUnvalidatedArrayKeys);
        fields = [FieldFor(source.fields.Single().Path, Policy(declarations))];
        conditions = nativeConditions.Select(condition => new ConditionalRegistration(condition.Attributes.Select(attribute =>
            FieldFor(ParsePath(attribute), Policy([condition.Rules], splitStrings: true))).ToArray(), condition.Predicate)).ToArray();
    }
}
