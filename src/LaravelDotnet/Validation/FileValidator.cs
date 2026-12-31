using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Validation;

/// <summary>Configures typed request validation, messages, date execution and application adapters.</summary>
public sealed class FileValidationOptions
{
    public IFileMimeTypeGuesser MimeTypeGuesser { get; set; } = LibmagicFileMimeTypeGuesser.Instance;
    public IImageDimensionsReader ImageDimensionsReader { get; set; } = ImageHeaderDimensionsReader.Instance;
    /// <summary>Resolves parsed active_url hosts, including their appended trailing dot.</summary>
    public Func<string, bool>? ActiveUrlResolver { get; set; }
    /// <summary>Supplies deterministic DNS responses for email:dns.</summary>
    public Func<string, EmailDnsQuery, EmailDnsResponse>? EmailDnsResolver { get; set; }
    /// <summary>Supplies trusted server-side upload text for email checks. Client filenames are never used implicitly.</summary>
    public Func<IFormFile, string>? EmailFileStringValue { get; set; }
    /// <summary>Registers application email strategies by their exact names.</summary>
    public IDictionary<string, Func<string, bool>> EmailValidators { get; } = new Dictionary<string, Func<string, bool>>(StringComparer.Ordinal);
    /// <summary>Clock used by relative date comparisons, snapshotted at construction.</summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;
    /// <summary>Timezone for date text and unspecified native dates.</summary>
    public TimeZoneInfo TimeZone { get; set; } = TimeZoneInfo.Utc;
    /// <summary>Counts database values for native exists/unique rules.</summary>
    public IPresenceVerifier? PresenceVerifier { get; set; }
    public ICurrentPasswordVerifier? CurrentPasswordVerifier { get; set; }
    /// <summary>Supplies the server-side string identity of uploads for database array comparison and bracketed ignore IDs.</summary>
    public Func<object, string>? DatabaseStringValue { get; set; }
    /// <summary>Named database builders, snapshotted when the validator is constructed.</summary>
    public IDictionary<string, DatabaseValidationRule> DatabaseRules { get; } = new Dictionary<string, DatabaseValidationRule>(StringComparer.OrdinalIgnoreCase);
    public bool StopOnFirstFailure { get; set; }
    public IDictionary<string, string> Messages { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
    public IDictionary<string, string> Attributes { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
    public IDictionary<string, JsonValidationRule> CustomRules { get; } = new Dictionary<string, JsonValidationRule>(StringComparer.OrdinalIgnoreCase);
    public IDictionary<string, IReadOnlyDictionary<string, string>> Values { get; } = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
    public IDictionary<string, Func<JsonValidationMessageContext, string>> Replacers { get; } = new Dictionary<string, Func<JsonValidationMessageContext, string>>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Validates typed request values, preserving IFormFile instances and nested file groups.</summary>
public sealed partial class FileValidator
{
    private readonly JsonValidator validator;
    public FileValidator(IReadOnlyDictionary<string, FileValidationRule> rules, Action<FileValidationOptions>? configure = null)
        : this(Declarations(rules), configure, splitStrings: true) { }
    public FileValidator(IReadOnlyDictionary<string, string> rules, Action<FileValidationOptions>? configure = null)
        : this(Declarations(rules), configure, splitStrings: true) { }
    /// <summary>Each string entry is one complete rule; entries may also be supported rule builders or JsonValidationRule callbacks.</summary>
    public FileValidator(IReadOnlyDictionary<string, object[]> rules, Action<FileValidationOptions>? configure = null)
        : this(rules, configure, splitStrings: false) { }
    /// <summary>Compiles mixed field declarations, including direct per-item rule factories, against each input.</summary>
    public FileValidator(IReadOnlyDictionary<string, object?> rules, Action<FileValidationOptions>? configure = null)
        : this(new Dictionary<string, object[]>(), configure, splitStrings: false, compilationSchema: rules ?? throw new ArgumentNullException(nameof(rules))) { }
    private FileValidator(IReadOnlyDictionary<string, object[]> rules, Action<FileValidationOptions>? configure, bool splitStrings, IReadOnlyDictionary<string, object?>? compilationSchema = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (rules.Values.Any(declarations => declarations is null || declarations.Any(rule => rule is not (string or JsonValidationRule or DatabaseValidationRule or INativeValidationRule or INativeStringRule or IParameterizedValidationRule or INativeRuleBundle or ForEachValidationRule or ConditionalValidationRules))))
            throw new ArgumentException("Rule arrays must contain only strings, supported rule builders or JsonValidationRule callbacks.", nameof(rules));
        if (compilationSchema is null && rules.Values.SelectMany(value => value).Any(rule => rule is ForEachValidationRule or ConditionalValidationRules))
        {
            compilationSchema = rules.ToDictionary(pair => pair.Key, pair => (object?)pair.Value, StringComparer.Ordinal);
            rules = new Dictionary<string, object[]>();
        }
        var options = new FileValidationOptions();
        configure?.Invoke(options);
        ArgumentNullException.ThrowIfNull(options.MimeTypeGuesser);
        ArgumentNullException.ThrowIfNull(options.ImageDimensionsReader);
        if (options.CustomRules.Values.Any(rule => rule is null)) throw new ArgumentException("Custom file rules must not be null.", nameof(configure));
        var emailValidators = options.EmailValidators.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        if (emailValidators.Any(pair => pair.Key.Length == 0 || pair.Value is null))
            throw new ArgumentException("Email validators require a name and implementation.", nameof(configure));
        var customRules = options.CustomRules.ToDictionary(pair => JsonValidator.NormalizeRuleName(pair.Key), pair => pair.Value, StringComparer.Ordinal);
        if (options.DatabaseRules.Any(pair => string.IsNullOrEmpty(JsonValidator.NormalizeRuleName(pair.Key)) || pair.Value is null))
            throw new ArgumentException("Database rules require a name and implementation.", nameof(configure));
        var databaseRules = options.DatabaseRules.ToDictionary(pair => JsonValidator.NormalizeRuleName(pair.Key), pair => pair.Value.Snapshot(), StringComparer.Ordinal);
        var policies = rules.Select((pair, index) => (pair.Key, Name: "native_file_policy_" + index.ToString(CultureInfo.InvariantCulture), Policy: new FilePolicy(pair.Value, options.MimeTypeGuesser, options.ImageDimensionsReader, customRules, options.ActiveUrlResolver, emailValidators, options.EmailDnsResolver, splitStrings, databaseRules, options.EmailFileStringValue))).ToArray();
        validator = new JsonValidator(policies.ToDictionary(policy => policy.Key, policy => policy.Name), target =>
        {
            target.StopOnFirstFailure = options.StopOnFirstFailure;
            target.PresenceVerifier = options.PresenceVerifier;
            target.CurrentPasswordVerifier = options.CurrentPasswordVerifier;
            target.NativeDatabaseStringValue = options.DatabaseStringValue;
            target.Clock = options.Clock;
            target.TimeZone = options.TimeZone;
            foreach (var policy in policies.Where(policy => policy.Policy.DateFormatDeclaration is not null)) target.NativeDateFormats[policy.Key] = policy.Policy.DateFormatDeclaration!;
            target.ActiveUrlResolver = options.ActiveUrlResolver;
            target.EmailDnsResolver = options.EmailDnsResolver;
            foreach (var pair in emailValidators) target.EmailValidators[pair.Key] = pair.Value;
            foreach (var pair in options.Messages) target.Messages[pair.Key] = pair.Value;
            foreach (var pair in options.Attributes) target.Attributes[pair.Key] = pair.Value;
            foreach (var pair in options.Values) target.Values[pair.Key] = pair.Value;
            foreach (var pair in options.Replacers) target.Replacers[pair.Key] = pair.Value;
            foreach (var policy in policies.Where(policy => policy.Policy.ConvertsBoolean)) target.NativeBooleanAttributes.Add(policy.Key);
            foreach (var policy in policies.Where(policy => policy.Policy.Numeric)) target.NativeNumericAttributes.Add(policy.Key);
            foreach (var policy in policies.Where(policy => policy.Policy.PrunesUnvalidatedArrayKeys)) target.NativePrunableArrayAttributes.Add(policy.Key);
            foreach (var policy in policies.Where(policy => policy.Policy.Array)) target.NativeArrayAttributes.Add(policy.Key);
            foreach (var policy in policies) target.CustomRules[policy.Name] = policy.Policy.CreateRule();
        });
        if (compilationSchema is not null) validator = validator.WithNativeCompilation(compilationSchema,
            new NativeValidationServices(options.MimeTypeGuesser, options.ImageDimensionsReader, customRules, options.ActiveUrlResolver, emailValidators, options.EmailDnsResolver, databaseRules, options.EmailFileStringValue));
    }
    private static Dictionary<string, object[]> Declarations(IReadOnlyDictionary<string, FileValidationRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (rules.Values.Any(rule => rule is null)) throw new ArgumentException("File policies must not be null.", nameof(rules));
        return rules.ToDictionary(pair => pair.Key, pair => pair.Value.BuildRules(), StringComparer.Ordinal);
    }
    private static Dictionary<string, object[]> Declarations(IReadOnlyDictionary<string, string> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (rules.Values.Any(rule => rule is null)) throw new ArgumentException("File declarations must not be null.", nameof(rules));
        return rules.ToDictionary(pair => pair.Key, pair => new object[] { pair.Value }, StringComparer.Ordinal);
    }
    public MessageBag Validate(IReadOnlyDictionary<string, object?> input)
    { ArgumentNullException.ThrowIfNull(input); return validator.ValidateFiles(input); }
    public MessageBag Validate(IReadOnlyDictionary<string, object?> input, IPresenceVerifier verifier)
    { ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(verifier); return validator.ValidateFiles(input, verifier: verifier); }
    internal MessageBag Validate(IReadOnlyDictionary<string, object?> input, Func<IPresenceVerifier?> resolvePresence) => validator.ValidateFiles(input, resolvePresence: resolvePresence);
    /// <summary>Validates once and selects rule-addressed values while retaining native objects and uploads.</summary>
    public Dictionary<string, object?> Validated(IReadOnlyDictionary<string, object?> input, bool excludeUnvalidatedArrayKeys = false)
    { ArgumentNullException.ThrowIfNull(input); return validator.ValidatedFiles(input, excludeUnvalidatedArrayKeys); }
    public Dictionary<string, object?> Validated(IReadOnlyDictionary<string, object?> input, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false)
    { ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(verifier); return validator.ValidatedFiles(input, excludeUnvalidatedArrayKeys, verifier); }
    /// <summary>Validates once and returns a detached container with selection and typed access helpers.</summary>
    public ValidatedInput Safe(IReadOnlyDictionary<string, object?> input, bool excludeUnvalidatedArrayKeys = false) =>
        new(Validated(input, excludeUnvalidatedArrayKeys));
    public Dictionary<string, object?> Safe(IReadOnlyDictionary<string, object?> input, string[] keys, bool excludeUnvalidatedArrayKeys = false) =>
        Safe(input, excludeUnvalidatedArrayKeys).Only(keys);
    public ValidatedInput Safe(IReadOnlyDictionary<string, object?> input, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false) =>
        new(Validated(input, verifier, excludeUnvalidatedArrayKeys));
    public Dictionary<string, object?> Safe(IReadOnlyDictionary<string, object?> input, string[] keys, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false) =>
        Safe(input, verifier, excludeUnvalidatedArrayKeys).Only(keys);
    public void ValidateOrThrow(IReadOnlyDictionary<string, object?> input, IPresenceVerifier verifier)
    { var errors = Validate(input, verifier); if (errors.Count > 0) throw new ValidationException(errors); }
    public void ValidateOrThrow(IReadOnlyDictionary<string, object?> input)
    { var errors = Validate(input); if (errors.Count > 0) throw new ValidationException(errors); }
}

internal sealed partial class FilePolicy
{
    private sealed record Constraint(string Name, string[] Parameters, JsonValidationRule? Custom = null, string?[]? CallbackParameters = null, JsonValidator.EmailRule? Email = null, JsonValidator.MembershipRule? Membership = null, bool DefaultConfirmation = false, JsonValidator.ArrayContentRule? Content = null, JsonValidator.AffixRule? Affix = null, string?[]? MessageParameters = null, JsonValidator.TimezoneRule? Timezone = null, Func<object?, bool>? DateFormat = null, string? DateFormatArguments = null, NativeRegexRule? Regex = null, INativeDatabaseRule? Database = null, INativeStringRule? StringRule = null, string? MessageAlias = null);
    private readonly Constraint[] constraints;
    private readonly Func<IReadOnlyList<object?>, Constraint> parameterCompiler;
    private readonly Func<string, Constraint> declarationCompiler;
    private readonly IFileMimeTypeGuesser mimeTypeGuesser;
    private readonly IImageDimensionsReader dimensionsReader;
    private readonly Func<string, bool>? activeUrlResolver;
    private readonly bool nullable, bail, sometimes;
    private readonly NativeValidationCompiler nativeCompiler;
    private readonly Func<IFormFile, string>? emailFileStringValue;
    internal bool ConvertsBoolean { get; }
    internal bool PrunesUnvalidatedArrayKeys { get; }
    internal string? DateFormatDeclaration => constraints.FirstOrDefault(rule => rule.DateFormat is not null)?.DateFormatArguments;
    internal bool Numeric => constraints.Any(rule => rule.Custom is null && rule.Name is "numeric" or "integer" or "decimal");
    internal bool Array => constraints.Any(rule => rule.Custom is null && rule.Name is "array" or "list");
    public FilePolicy(object[] declarations, IFileMimeTypeGuesser mimeTypeGuesser, IImageDimensionsReader dimensionsReader, IReadOnlyDictionary<string, JsonValidationRule> customRules, Func<string, bool>? activeUrlResolver, IReadOnlyDictionary<string, Func<string, bool>> emailValidators, Func<string, EmailDnsQuery, EmailDnsResponse>? emailDnsResolver, bool splitStrings, IReadOnlyDictionary<string, DatabaseRuleSnapshot> databaseRules, Func<IFormFile, string>? emailFileStringValue = null)
    {
        this.activeUrlResolver = activeUrlResolver;
        this.mimeTypeGuesser = mimeTypeGuesser;
        this.dimensionsReader = dimensionsReader;
        this.emailFileStringValue = emailFileStringValue;
        var services = new NativeValidationServices(mimeTypeGuesser, dimensionsReader, customRules, activeUrlResolver, emailValidators, emailDnsResolver, databaseRules, emailFileStringValue);
        nativeCompiler = (values, configuration) => configuration.WithNativePolicy(values, services);
        declarations = declarations.SelectMany(declaration => declaration is INativeRuleBundle bundle
            ? bundle.ToString().Split('|').Cast<object>() : [declaration]).ToArray();
        declarations = declarations.Select(declaration => declaration is IParameterizedValidationRule parameterized
            ? new ParameterizedRuleSnapshot(parameterized.ToArray()) : declaration).ToArray();
        IEnumerable<string> Tokens(string declaration) => splitStrings ? declaration.Split('|', StringSplitOptions.RemoveEmptyEntries) : [declaration];
        PrunesUnvalidatedArrayKeys = declarations.OfType<string>().SelectMany(Tokens).Any(token => token is "array" or "list");
        ConvertsBoolean = declarations.OfType<string>().SelectMany(Tokens).Contains("boolean", StringComparer.Ordinal);
        Constraint CompileDeclaration(string token, IReadOnlyList<object?>? supplied = null)
        {
            var colon = token.IndexOf(':');
            var name = NativeRuleName(AsciiLower((colon < 0 ? token : token[..colon]).AsSpan().Trim(" \t\n\r\0\v").ToString()));
            if (databaseRules.TryGetValue(JsonValidator.NormalizeRuleName(name), out var databaseDefinition)) return DatabaseConstraint(databaseDefinition);
            if (name is "exists" or "unique") return new Constraint(name, [], Database: JsonValidator.CompileNativeDatabase(name == "unique", colon < 0 ? null : token[(colon + 1)..]));
            if (name is "regex" or "not_regex") return new Constraint(name, colon < 0 ? [] : [token[(colon + 1)..]], Regex: new NativeRegexRule(name, colon < 0 ? null : token[(colon + 1)..]), MessageAlias: RegexMessageAlias((colon < 0 ? token : token[..colon]).AsSpan().Trim(" \t\n\r\0\v").ToString()));
            string?[] NativeParameters() => supplied is not null
                ? supplied.Select(value => value is null ? null : NativeRuleDeclaration.ParameterText(value)).ToArray()
                : colon < 0 ? [] : JsonValidator.ParseNativeCustomParameters(token[(colon + 1)..]);
            var parameters = supplied is not null ? NativeParameters().Select(value => value ?? "").ToArray()
                : colon < 0 ? [] : JsonValidator.ParseFileParameters(token[(colon + 1)..]);
            if (name == "current_password") return new Constraint(name, parameters, CurrentPasswordValidationRule.NativeRule(), NativeParameters());
            if (name == "array_keys") return new Constraint(name, parameters, MessageParameters: NativeParameters());
            if (IsDateComparison(name)) return new Constraint(name, parameters, MessageParameters: name == "date_equals" && (colon >= 0 || supplied is not null) && NativeParameters() is [null] ? [null] : null);
            if (name == "date_format") return new Constraint(name, parameters, DateFormat: JsonValidator.CompileNativeDateFormat(colon < 0 ? null : token[(colon + 1)..]), DateFormatArguments: colon < 0 ? null : token[(colon + 1)..], MessageParameters: NativeParameters());
            if (name == "timezone") return new Constraint(name, parameters, Timezone: supplied is null ? JsonValidator.TimezoneRule.Parse(colon < 0 ? null : token[(colon + 1)..]) : JsonValidator.TimezoneRule.FromParameters(NativeParameters()), MessageParameters: NativeParameters());
            if (name is "starts_with" or "ends_with" or "doesnt_start_with" or "doesnt_end_with") return new Constraint(name, parameters, Affix: new JsonValidator.AffixRule(name, parameters), MessageParameters: NativeParameters());
            if (name is "contains" or "doesnt_contain") return new Constraint(name, parameters, Content: new JsonValidator.ArrayContentRule(name == "doesnt_contain", NativeParameters()));
            if (name is "in" or "not_in") return new Constraint(name, parameters, Membership: new JsonValidator.MembershipRule(name == "not_in", NativeParameters()));
            if (name == "email") return new Constraint(name, parameters, Email: new JsonValidator.EmailRule(colon < 0 ? null : token[(colon + 1)..], emailValidators, emailDnsResolver));
            if (name is not ("file" or "extensions" or "mimes" or "mimetypes" or "image" or "dimensions" or "encoding" or "min" or "max" or "size" or "between" or "required" or "present" or "filled" or "missing" or "prohibited" or "nullable" or "bail" or "sometimes" or "boolean" or "array" or "accepted" or "declined" or "string" or "integer" or "numeric" or "decimal" or "multiple_of" or "json" or "active_url" or "same" or "different" or "confirmed" or "in_array" or "date" or "distinct") && !IsNativeExclusion(name) && !IsReferencePresence(name) && !IsValuePresence(name) && !IsSizeComparison(name) && !IsDigitRule(name) && !IsArrayShape(name) && !IsTextRule(name) && !IsIdentifierRule(name) && !IsDateComparison(name))
            {
                if (customRules.TryGetValue(JsonValidator.NormalizeRuleName(name), out var applicationRule))
                    return new Constraint(name, parameters, Bind(applicationRule), NativeParameters());
                throw new ArgumentException($"Unsupported uploaded-file rule [{token}].", nameof(declarations));
            }
            if (name is "min" or "max" or "size" or "between")
                JsonValidator.ValidateNativeSizeBounds(name, parameters);
            return new Constraint(name, parameters, DefaultConfirmation: name == "confirmed" && (NativeParameters().Length == 0 || NativeParameters()[0] is null));
        }
        parameterCompiler = values => values.Count == 0
            ? throw new ArgumentException("Parameterized rules require a rule name.")
            : CompileDeclaration(NativeRuleDeclaration.ParameterText(values[0]), values.Skip(1).ToArray());
        declarationCompiler = token => CompileDeclaration(token);
        constraints = declarations.SelectMany(declaration => declaration is INativeStringRule stringRule
            ? new[] { new Constraint("", [], StringRule: stringRule) }
            : declaration is DatabaseValidationRule database
            ? new[] { DatabaseConstraint(database.Snapshot()) }
            : declaration is INativeValidationRule nativeRule
            ? new[] { CustomConstraint(nativeRule.SnapshotNativeRule()) }
            : declaration is JsonValidationRule custom
            ? new[] { CustomConstraint(custom) }
            : Tokens((string)declaration).Where(token => !token.AsSpan().Trim(" \t\n\r\0\v").IsEmpty).Select(token => CompileDeclaration(token))).ToArray();

        nullable = constraints.Any(rule => rule.Custom is null && rule.Name == "nullable");
        bail = constraints.Any(rule => rule.Custom is null && rule.Name == "bail");
        sometimes = constraints.Any(rule => rule.Custom is null && rule.Name == "sometimes");
    }
    private JsonValidationRule Bind(JsonValidationRule rule) => rule.BindNative?.Invoke(nativeCompiler) ?? rule;
    private Constraint CustomConstraint(JsonValidationRule rule) => new(rule.MessageName ?? "custom", [], Bind(rule), []);

    private static Constraint DatabaseConstraint(DatabaseRuleSnapshot snapshot) =>
        new(snapshot.Unique ? "unique" : "exists", [], Database: JsonValidator.CompileNativeDatabase(snapshot));

    internal JsonValidationRule CreateRule() => new(Validate, implicitRule: true)
    {
        AsyncValidate = (context, token) => ValidateCore(context, constraints, allowAsync: true, token),
        PrepareNative = constraints.Any(rule => rule.StringRule is not null) ? () =>
        {
            var prepared = constraints.SelectMany(PrepareConstraint).ToArray();
            return new JsonValidationRule(context => Validate(context, prepared), implicitRule: true)
            { AsyncValidate = (context, token) => ValidateCore(context, prepared, allowAsync: true, token) };
        } : null
    };

    private IEnumerable<Constraint> PrepareConstraint(Constraint rule)
    {
        if (rule.StringRule is not { } stringRule) { yield return rule; yield break; }
        if (stringRule is IParameterizedValidationRule parameterized) { yield return parameterCompiler(parameterized.ToArray()); yield break; }
        var declaration = stringRule.ToString();
        if (declaration.Length == 0) yield break;
        yield return declarationCompiler(declaration);
    }

    public void Validate(JsonFieldValidationContext context) => Validate(context, constraints);
    private void Validate(JsonFieldValidationContext context, Constraint[] constraints) =>
        ValidationExecution.CompleteSynchronously(ValidateCore(context, constraints, allowAsync: false, CancellationToken.None));

    private async ValueTask ValidateCore(JsonFieldValidationContext context, Constraint[] constraints, bool allowAsync, CancellationToken cancellationToken)
    {
        var value = context.NativeValue;
        if (value is JsonElement nativeJson)
        {
            if (nativeJson.ValueKind == JsonValueKind.String) value = nativeJson.GetString();
            else if (nativeJson.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) value = null;
        }
        var missing = context.Value.ValueKind == JsonValueKind.Undefined;
        if (missing && sometimes && !constraints.Any(rule => IsNativeExclusion(rule.Name))) return;
        var blank = value is string text && text.AsSpan().Trim(" \t\n\r\0\v").IsEmpty;
        var file = value as IFormFile;
        bool Empty() => missing || IsEmptyNative(value);
        var detected = false;
        string? mimeType = null;
        var dimensionsRead = false;
        ImageDimensions? dimensions = null;
        string? Detect()
        {
            if (detected) return mimeType;
            mimeType = UploadedFileStreams.Read(file!, mimeTypeGuesser.GuessMimeType);
            detected = true;
            return mimeType;
        }
        foreach (var rule in constraints)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (rule.Custom is null && IsNativeExclusion(rule.Name))
            {
                if (ShouldExcludeNative(rule.Name, context.BindNativeReferences(rule.Parameters), context))
                { if (context.ExcludeNative()) return; }
                continue;
            }
            if (missing && sometimes) continue;
            if (rule.Database is { } database)
            {
                if (missing || blank || nullable && value is null || context.Errors.Has(context.Attribute)) continue;
                var result = context.NativeDatabase(database);
                if (!result.Passed) context.FailNative(rule.Name, database.Unique ? "The :attribute has already been taken." : "The selected :attribute is invalid.", result.Parameters);
                if (bail && context.HasFailed) break;
                continue;
            }
            if (rule.Custom is { } custom)
            {
                if (!custom.IsImplicit && (missing || blank || nullable && value is null)) continue;
                var scoped = context.ForNativeRule(custom, rule.Name, rule.CallbackParameters!, nullable);
                var count = context.Errors.Count;
                if (allowAsync) await custom.ApplyAsync(scoped, cancellationToken).ConfigureAwait(false);
                else custom.Apply(scoped);
                cancellationToken.ThrowIfCancellationRequested();
                if ((scoped.HasFailed || context.Errors.Count > count) && (bail || custom.IsImplicit)) break;
                continue;
            }
            if (rule.Name is "bail" or "nullable" or "sometimes") continue;
            var implicitPresence = IsImplicitPresence(rule.Name);
            if (!implicitPresence && (missing || blank || nullable && value is null)) continue;
            var references = rule.Name == "date_equals" ? rule.Parameters : IsReferencePresence(rule.Name) || IsValuePresence(rule.Name) || IsSizeComparison(rule.Name) || IsDateComparison(rule.Name) || rule.Name is "same" or "different" or "confirmed" ? context.BindNativeReferences(rule.Parameters) : null;
            var numeric = Numeric || IsSizeComparison(rule.Name) && JsonValidator.NativeNumeric(NativePlain(value));
            string? error = null;
            switch (rule.Name)
            {
                case "required":
                    if (Empty()) error = "The :attribute field is required.";
                    break;
                case "present":
                    if (missing) error = "The :attribute field must be present.";
                    break;
                case "filled":
                    if (!missing && Empty()) error = "The :attribute field must have a value.";
                    break;
                case "missing":
                    if (!missing) error = "The :attribute field must be missing.";
                    break;
                case "prohibited":
                    if (!Empty()) error = "The :attribute field is prohibited.";
                    break;
                case "file": if (file is null) error = "The :attribute field must be a file."; break;
                case "boolean": if (!NativeBoolean(value, rule.Parameters)) error = "The :attribute field must be true or false."; break;
                case "accepted": if (!NativeAcceptance(value, true)) error = "The :attribute field must be accepted."; break;
                case "declined": if (!NativeAcceptance(value, false)) error = "The :attribute field must be declined."; break;
                case "array": if (!NativeArray(value, rule.Parameters)) error = "The :attribute field must be an array."; break;
                case "regex" or "not_regex":
                    if (!rule.Regex!.Passes(value)) error = "The :attribute field format is invalid.";
                    break;
                case "distinct":
                    if (!context.NativeDistinct(rule.Parameters)) error = "The :attribute field has a duplicate value.";
                    break;
                case "date_equals" or "before" or "before_or_equal" or "after" or "after_or_equal":
                    if (rule.Parameters.Length == 0) throw new ArgumentException($"Validation rule {rule.Name} requires at least 1 parameters.");
                    if (!context.NativeDateComparison(rule.Name, rule.MessageParameters ?? references!)) error = rule.Name switch
                    {
                        "date_equals" => "The :attribute field must be a date equal to :date.",
                        "before" => "The :attribute field must be a date before :date.",
                        "before_or_equal" => "The :attribute field must be a date before or equal to :date.",
                        "after" => "The :attribute field must be a date after :date.",
                        _ => "The :attribute field must be a date after or equal to :date."
                    };
                    break;
                case "date":
                    if (!JsonValidator.NativeCalendarDate(value)) error = "The :attribute field must be a valid date.";
                    break;
                case "date_format":
                    if (!rule.DateFormat!(value)) error = "The :attribute field must match the format :format.";
                    break;
                case "timezone":
                    if (!rule.Timezone!.PassesNative(value)) error = "The :attribute field must be a valid timezone.";
                    break;
                case "starts_with" or "ends_with" or "doesnt_start_with" or "doesnt_end_with":
                    if (!rule.Affix!.PassesNative(value)) error = rule.Affix.FailureTemplate;
                    break;
                case "contains" or "doesnt_contain":
                    if (!rule.Content!.PassesNative(value)) error = rule.Name == "contains" ? "The :attribute field is missing a required value." : "The :attribute field must not contain any of the following: :values.";
                    break;
                case "in_array":
                    if (rule.Parameters.Length == 0) throw new ArgumentException("Validation rule in_array requires at least 1 parameters.");
                    if (!JsonValidator.NativeReferenceMembership(value, context.NativeInput, rule.Parameters[0])) error = "The :attribute field must exist in :other.";
                    break;
                case "same" or "different" or "confirmed":
                    error = NativeFieldEqualityError(rule.Name, value, references!, rule.DefaultConfirmation, context);
                    break;
                case "in" or "not_in":
                    if (!rule.Membership!.PassesNative(value, constraints.Any(constraint => constraint.Custom is null && constraint.Name == "array"))) error = "The selected :attribute is invalid.";
                    break;
                case "email":
                    var emailValue = NativePlain(value);
                    var emailText = emailValue is IFormFile emailFile ? emailFileStringValue?.Invoke(emailFile)
                        : emailValue is string emailString ? emailString : emailValue is not null && !emailValue.GetType().IsValueType ? DataString.Read(emailValue, strict: true) : null;
                    if (emailText is null || !rule.Email!.Passes(emailText)) error = "The :attribute field must be a valid email address.";
                    break;
                case "active_url":
                    if (NativePlain(value) is not string activeUrl || !ActiveUrlValidationRule.Check(activeUrl, activeUrlResolver)) error = "The :attribute field must be a valid URL.";
                    break;
                case "json":
                    var jsonValue = NativePlain(value);
                    var jsonText = jsonValue is IFormFile || Arr.Accessible(jsonValue) ? null : jsonValue is bool flag ? flag ? "1" : "" : DataString.Read(jsonValue, strict: true);
                    if (!Str.IsJson(jsonText)) error = "The :attribute field must be a valid JSON string.";
                    break;
                case "list" or "array_keys" or "required_array_keys" or "in_array_keys": error = ArrayShapeError(rule.Name, NativePlain(value), rule.Parameters); break;
                case "string" or "integer" or "numeric" or "decimal": error = JsonValidator.NativeScalarError(rule.Name, NativePlain(value), rule.Parameters); break;
                case "ascii" or "alpha" or "alpha_num" or "alpha_dash" or "lowercase" or "uppercase" or "base64": error = JsonValidator.NativeTextError(rule.Name, NativePlain(value), rule.Parameters); break;
                case "ip" or "ipv4" or "ipv6" or "mac_address" or "hex_color" or "uuid" or "ulid" or "url": error = JsonValidator.NativeIdentifierError(rule.Name, NativePlain(value), rule.Parameters); break;
                case "digits" or "digits_between" or "min_digits" or "max_digits": error = JsonValidator.NativeDigitsError(rule.Name, NativePlain(value), rule.Parameters); break;
                case "multiple_of": error = JsonValidator.NativeMultipleOfError(NativePlain(value), rule.Parameters); break;
                case "gt" or "gte" or "lt" or "lte":
                    if (!JsonValidator.NativeComparisonPasses(rule.Name, references!, NativePlain(value), context, numeric))
                    {
                        var verb = rule.Name switch { "gt" => "greater than", "gte" => "greater than or equal to", "lt" => "less than", _ => "less than or equal to" };
                        error = "The :attribute field must be " + verb + " :value" + (numeric ? "" : Array ? " items" : file is null ? " characters" : " kilobytes") + ".";
                    }
                    break;
                case "extensions":
                    var extension = file is null ? "" : Extension(file.FileName);
                    if (file is null || BlocksPhp(file, rule.Parameters) || !rule.Parameters.Any(parameter => Arr.ValuesEqual(extension, parameter, strict: false)))
                        error = "The :attribute field must have one of the following extensions: :values.";
                    break;
                case "mimes":
                    if (!MatchesMimes(file, rule.Parameters, Detect))
                        error = "The :attribute field must be a file of type: :values.";
                    break;
                case "image":
                    var imageTypes = rule.Parameters.Contains("allow_svg", StringComparer.Ordinal) ? ImageMimes.Append("svg").ToArray() : ImageMimes;
                    if (!MatchesMimes(file, imageTypes, Detect)) error = "The :attribute field must be an image.";
                    break;
                case "encoding":
                    if (rule.Parameters.Length == 0) throw new ArgumentException("Validation rule encoding requires at least 1 parameters.");
                    var encoding = EncodingByteValidator.Create(rule.Parameters[0]);
                    if (!(file is null ? encoding.CheckValue(value) : UploadedFileStreams.Read(file, encoding.Check)))
                        error = "The :attribute field must be encoded in :encoding.";
                    break;
                case "dimensions":
                    var validDimensions = false;
                    if (file is not null)
                    {
                        if (Detect() is "image/svg+xml" or "image/svg")
                            validDimensions = constraints.Any(sibling => sibling.Custom is null &&
                                (sibling.Name == "image" && sibling.Parameters.Contains("allow_svg", StringComparer.Ordinal) ||
                                 sibling.Name == "mimes" && sibling.Parameters.Any(p => AsciiLower(p) == "svg") ||
                                 sibling.Name == "mimetypes" && sibling.Parameters.Any(p => AsciiLower(p) is "image/svg+xml" or "image/svg")));
                        else
                        {
                            if (!dimensionsRead) { dimensions = UploadedFileStreams.Read(file, dimensionsReader.ReadDimensions); dimensionsRead = true; }
                            validDimensions = dimensions is { } found && ImageDimensionsConstraint.Check(found, rule.Parameters);
                        }
                    }
                    if (!validDimensions) error = "The :attribute field has invalid image dimensions.";
                    break;
                case "mimetypes":
                    if (file is null || BlocksPhp(file, rule.Parameters)) { error = "The :attribute field must be a file of type: :values."; break; }
                    var type = Detect();
                    var wildcard = (type ?? "").Split('/')[0] + "/*";
                    if (!rule.Parameters.Any(parameter => Arr.ValuesEqual(type, parameter, strict: false) || Arr.ValuesEqual(wildcard, parameter, strict: false)))
                        error = "The :attribute field must be a file of type: :values.";
                    break;
                default:
                    if (references is not null)
                    {
                        error = IsValuePresence(rule.Name) ? ValuePresenceError(rule.Name, references, context, missing, value) : ReferencePresenceError(rule.Name, references, context, missing, value);
                        break;
                    }
                    var valid = JsonValidator.NativeSizePasses(rule.Name, rule.Parameters, NativePlain(value), numeric);
                    if (!valid)
                    {
                        var unit = numeric ? "" : Array ? " items" : file is null ? " characters" : " kilobytes";
                        error = rule.Name switch
                        {
                            "min" when Array && !numeric => "The :attribute field must have at least :min items.",
                            "max" when Array && !numeric => "The :attribute field must not have more than :max items.",
                            "size" when Array && !numeric => "The :attribute field must contain :size items.",
                            "between" when Array && !numeric => "The :attribute field must have between :min and :max items.",
                            "min" => "The :attribute field must be at least :min" + unit + ".",
                            "max" => "The :attribute field must not be greater than :max" + unit + ".",
                            "size" => "The :attribute field must be :size" + unit + ".",
                            _ => "The :attribute field must be between :min and :max" + unit + "."
                        };
                    }
                    break;
            }
            if (error is null) continue;
            if (rule.Regex is not null && rule.MessageAlias is { } alias && alias != rule.Name) error = "validation." + alias;
            context.FailNative(rule.MessageAlias ?? rule.Name, error, rule.MessageParameters ?? rule.Membership?.Parameters ?? rule.Content?.Parameters ?? references ?? rule.Parameters);
            if (implicitPresence || bail) break;
        }
    }
    private static readonly HashSet<string> BlockedPhp = new(StringComparer.Ordinal) { "php", "php3", "php4", "php5", "php7", "php8", "phtml", "phar" };
    private static readonly string[] ImageMimes = ["jpg", "jpeg", "png", "gif", "bmp", "webp", "avif", "heic", "heif"];
    private static bool MatchesMimes(IFormFile? file, string[] parameters, Func<string?> detect)
    {
        if (file is null || BlocksPhp(file, parameters)) return false;
        var extension = FileMimeExtensions.Guess(detect());
        var jpeg = parameters.Contains("jpg", StringComparer.Ordinal) || parameters.Contains("jpeg", StringComparer.Ordinal);
        return (jpeg && extension is "jpg" or "jpeg") || parameters.Any(parameter => Arr.ValuesEqual(extension, parameter, strict: false));
    }
    private static bool BlocksPhp(IFormFile file, string[] parameters) => !parameters.Contains("php", StringComparer.Ordinal) && BlockedPhp.Contains(Extension(file.FileName).AsSpan().Trim(" \t\n\r\0\v").ToString());
    private static string Extension(string name)
    {
        var start = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\')) + 1;
        var dot = name.LastIndexOf('.');
        return dot < start ? "" : AsciiLower(name[(dot + 1)..]);
    }
    internal static string AsciiLower(string value) => string.Concat(value.Select(character => character is >= 'A' and <= 'Z' ? (char)(character + ('a' - 'A')) : character));
}
