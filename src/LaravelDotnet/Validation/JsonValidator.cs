using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Validates JSON fields against Laravel pipe-delimited rules.</summary>
public sealed partial class JsonValidator
{
    private enum Rule
    {
        Required, Present, Filled, String, Boolean, BooleanStrict, Array, Sometimes, Nullable, Bail,
        Integer, IntegerStrict, Numeric, NumericStrict, SizeCheck, HexColor, MacAddress, List, Accepted, Declined,
        Missing, Prohibited, Ascii, Alpha, AlphaAscii, AlphaNum, AlphaNumAscii, AlphaDash, AlphaDashAscii, Affix, Decimal,
        RequiredArrayKeys, ArrayKeys, InArrayKeys, Base64, Ip, Ipv4, Ipv6, Ulid, Uuid, Same, Different, Confirmed,
        RequiredWith, RequiredWithAll, RequiredWithout, RequiredWithoutAll, PresentWith, PresentWithAll, MissingWith, MissingWithAll,
        RequiredIfAccepted, RequiredIfDeclined, ProhibitedIfAccepted, ProhibitedIfDeclined, Prohibits, Json, Url, Membership, Distinct, InArray,
        RequiredIf, RequiredUnless, ProhibitedIf, ProhibitedUnless, PresentIf, PresentUnless, MissingIf, MissingUnless, AcceptedIf, DeclinedIf,
        Gt, Gte, Lt, Lte, Lowercase, Uppercase, MultipleOf, Contains, DoesntContain,
        Exclude, ExcludeIf, ExcludeUnless, ExcludeWith, ExcludeWithout, Custom, Exists, Unique, Timezone, DateFormat,
        Date, DateEquals, Email, ActiveUrl, File, Extensions, Mimes, Mimetypes, Image, Dimensions, Encoding, BeforeDate, BeforeOrEqualDate, AfterDate, AfterOrEqualDate
    }
    private sealed record Segment(string Name, bool Wildcard);
    private sealed record Check(Rule Kind, SizeLimit? Size = null, AffixRule? Affix = null, DecimalPlaces? Places = null,
        string[]? Keys = null, HashSet<string>? Allowed = null, object? UuidVersion = null, Segment[][]? Others = null,
        MembershipRule? Membership = null, ReferenceMembership? Reference = null, ValueCondition? Condition = null,
        ArrayContentRule? Content = null, JsonValidationRule? Custom = null, string?[]? Parameters = null, Segment[]? DistinctPath = null,
        string Name = "", string?[]? MessageParameters = null, DatabaseRule? Database = null, TimezoneRule? Timezone = null, DateFormatRule? DateFormat = null, EmailRule? Email = null,
        Segment[]? NativeBindingPath = null);
    private sealed record Field(Segment[] Path, Check[] Rules, bool ConvertsBoolean, bool NativeNumeric = false, bool NativeArray = false, DateFormatRule? NativeDateFormat = null, bool NativePrunableArray = false)
    {
        public bool Sometimes { get; } = Rules.Any(r => r.Kind == Rule.Sometimes);
        public bool Nullable { get; } = Rules.Any(r => r.Kind == Rule.Nullable);
        public bool Bail { get; } = Rules.Any(r => r.Kind == Rule.Bail);
        public bool Numeric { get; } = NativeNumeric || Rules.Any(r => r.Kind is Rule.Integer or Rule.Numeric or Rule.IntegerStrict or Rule.NumericStrict or Rule.Decimal);
        public bool File { get; } = Rules.Any(r => r.Kind == Rule.File);
        public bool Array { get; } = NativeArray || Rules.Any(r => r.Kind is Rule.Array or Rule.List);
    }
    private readonly Func<string, bool>? activeUrlResolver;
    private readonly Field[] fields;
    private readonly bool stopOnFirstFailure;
    private readonly bool clockConfigured, timeZoneConfigured;
    private readonly TimeProvider clock;
    private readonly TimeZoneInfo timeZone;
    private readonly IPresenceVerifier? presenceVerifier;
    private readonly ICurrentPasswordVerifier? currentPasswordVerifier;
    private readonly Func<object, string>? nativeDatabaseStringValue;
    private readonly Action<JsonValidationContext>[] after;
    private readonly Func<JsonValidationContext, CancellationToken, ValueTask>[] afterAsync;
    private readonly ValidationMessages messages;
    private readonly ConditionalRegistration[] conditions;
    private readonly IReadOnlyDictionary<string, JsonValidationRule> nativeCustomRules;
    private readonly IReadOnlyDictionary<string, DatabaseRuleSnapshot> nativeDatabaseRules;
    private readonly IReadOnlyDictionary<string, Func<string, bool>> nativeEmailValidators;
    private readonly Func<string, EmailDnsQuery, EmailDnsResponse>? nativeEmailDnsResolver;
    private readonly JsonValidationOptions.ConditionalRegistration[] nativeConditions;
    private readonly bool nativeProtectedAttributes;
    private sealed record ConditionalRegistration(Field[] Fields, Func<JsonConditionalValidationContext, bool> Predicate);
    private sealed record ResolvedField(Field Field, string[] Path);
    private sealed class ValidationRun(JsonElement root, Field[] fields, ValidationMessages messages)
    {
        public CancellationToken CancellationToken { get; init; }
        private DateTimeOffset? now;
        public Func<string, bool>? ActiveUrlResolver { get; init; }
        public TimeProvider Clock { get; init; } = TimeProvider.System;
        public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Utc;
        public Func<DateTimeOffset>? ResolveNow { get; init; }
        public DateTimeOffset Now => now ??= ResolveNow?.Invoke() ?? Clock.GetUtcNow();
        public object? NativeRoot { get; set; }
        public Func<object, string>? NativeDatabaseStringValue { get; init; }
        public JsonElement Root { get; set; } = root;
        public Field[] Fields { get; set; } = fields;
        public ValidationMessages Messages { get; } = messages;
        public bool NativeLiteralLabelScope { get; init; }
        public MessageBag Errors { get; } = new();
        public IPresenceVerifier? PresenceVerifier { get; set; }
        public ICurrentPasswordVerifier? CurrentPasswordVerifier { get; set; }
        public Func<ICurrentPasswordVerifier?>? ResolveCurrentPassword { get; init; }
        public Func<IPresenceVerifier?>? ResolvePresence { get; init; }
        public HashSet<string> WildcardAttributes { get; } = new(StringComparer.Ordinal);
        public List<ResolvedField> Resolved { get; } = [];
        public List<string[]> Exclusions { get; } = [];
        public HashSet<string> RemovedRules { get; } = new(StringComparer.Ordinal);
        public bool IsExcluded(string[] path) => Exclusions.Any(excluded =>
            path.Length >= excluded.Length && path.AsSpan(0, excluded.Length).SequenceEqual(excluded));
        public Dictionary<string, List<NativeDistinctValue>> NativeDistinctValues { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<DistinctValue>> DistinctValues { get; } = new(StringComparer.Ordinal);
        public HashSet<Rule> NumericComparisons { get; } = [];
        public bool IsNumeric(Field field) => field.Numeric || field.Rules.Any(check => NumericComparisons.Contains(check.Kind));
    }

    public JsonValidator(IReadOnlyDictionary<string, string> rules) : this(rules, null) { }

    /// <summary>Compiles mixed declarations and per-item rule factories against each validation input.</summary>
    public JsonValidator(IReadOnlyDictionary<string, object?> rules, Action<JsonValidationOptions>? configure = null)
        : this(new Dictionary<string, string>(), configure)
    {
        ArgumentNullException.ThrowIfNull(rules);
        nativeCompilation = (rules.ToDictionary(pair => NativeRuleCompilation.ProtectAttribute(pair.Key), pair => NativeRuleCompilation.Capture(pair.Value), StringComparer.Ordinal), NativeValidationServices.Default);
    }

    public JsonValidator(IReadOnlyDictionary<string, string> rules, Action<JsonValidationOptions>? configure)
    {
        var options = new JsonValidationOptions();
        configure?.Invoke(options);
        presenceVerifier = options.PresenceVerifier;
        currentPasswordVerifier = options.CurrentPasswordVerifier;
        nativeDatabaseStringValue = options.NativeDatabaseStringValue;
        clockConfigured = options.ClockConfigured;
        timeZoneConfigured = options.TimeZoneConfigured;
        clock = options.Clock ?? throw new ArgumentException("A validation clock is required.", nameof(configure));
        timeZone = options.TimeZone ?? throw new ArgumentException("A validation timezone is required.", nameof(configure));
        messages = new ValidationMessages(options.Messages, options.Attributes, options.Values, options.Replacers);
        activeUrlResolver = options.ActiveUrlResolver;
        stopOnFirstFailure = options.StopOnFirstFailure;
        after = options.After.ToArray();
        afterAsync = options.AfterAsync.ToArray();
        if (afterAsync.Any(callback => callback is null)) throw new ArgumentException("Async after callbacks must not be null.", nameof(configure));
        if (after.Any(callback => callback is null)) throw new ArgumentException("After callbacks must not be null.", nameof(configure));
        var emailValidators = options.EmailValidators.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        if (emailValidators.Any(pair => pair.Key.Length == 0 || pair.Value is null))
            throw new ArgumentException("Email validators require a name and implementation.", nameof(configure));
        var customRules = options.CustomRules.ToDictionary(pair => NormalizeRuleName(pair.Key), pair => pair.Value, StringComparer.Ordinal);
        var databaseRules = options.DatabaseRules.ToDictionary(pair => NormalizeRuleName(pair.Key), pair => pair.Value.Snapshot(), StringComparer.Ordinal);
        nativeCustomRules = customRules;
        nativeDatabaseRules = databaseRules;
        nativeEmailValidators = emailValidators;
        nativeEmailDnsResolver = options.EmailDnsResolver;
        nativeConditions = options.Conditions.Select(condition => condition with { Attributes = condition.Attributes.ToArray() }).ToArray();
        if (customRules.Any(pair => pair.Key.Length == 0 || pair.Value is null))
            throw new ArgumentException("Custom validation rules require a name and implementation.", nameof(configure));
        Field CompileField(string attribute, string declaration) => new(ParsePath(attribute),
            declaration.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(token => ParseRule(token, customRules, databaseRules, emailValidators, options.EmailDnsResolver)).ToArray(), declaration.Split('|').Contains("boolean", StringComparer.Ordinal) || options.NativeBooleanAttributes.Contains(attribute),
                options.NativeNumericAttributes.Contains(attribute), options.NativeArrayAttributes.Contains(attribute), options.NativeDateFormats.TryGetValue(attribute, out var nativeFormat) ? new DateFormatRule(nativeFormat) : null, options.NativePrunableArrayAttributes.Contains(attribute));
        fields = rules.Select(pair => CompileField(pair.Key, pair.Value)).ToArray();
        conditions = options.Conditions.Select(condition => new ConditionalRegistration(
            condition.Attributes.Select(attribute => CompileField(attribute, condition.Rules)).ToArray(), condition.Predicate)).ToArray();
    }

    private static Segment[] ParsePath(string path) => Regex.Split(NativeRuleCompilation.RestoreAttribute(path), @"(?<!\\)\.").Select(key =>
        new Segment(key.Replace(@"\.", ".").Replace(@"\*", "*"), key == "*")).ToArray();

    public MessageBag Validate(JsonElement input) => RunValidation(input).Errors;

    /// <summary>Validates using a per-call database verifier, overriding the configured verifier.</summary>
    public MessageBag Validate(JsonElement input, IPresenceVerifier verifier)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        return RunValidation(input, verifier).Errors;
    }

    internal MessageBag Validate(JsonElement input, Func<IPresenceVerifier?> resolvePresence) =>
        RunValidation(input, resolvePresence: resolvePresence).Errors;

    private ValidationRun RunValidation(JsonElement input, IPresenceVerifier? verifier = null, Func<IPresenceVerifier?>? resolvePresence = null,
        string[]? nestedPath = null, ValidationRun? parent = null, object? nativeInput = null) =>
        ValidationExecution.CompleteSynchronously(RunValidationCore(input, verifier, resolvePresence, nestedPath, parent, nativeInput, allowAsync: false));

    private async ValueTask<ValidationRun> RunValidationCore(JsonElement input, IPresenceVerifier? verifier = null, Func<IPresenceVerifier?>? resolvePresence = null,
        string[]? nestedPath = null, ValidationRun? parent = null, object? nativeInput = null, bool allowAsync = true, CancellationToken cancellationToken = default, Func<ICurrentPasswordVerifier?>? resolveCurrentPassword = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!allowAsync && afterAsync.Length > 0) throw new InvalidOperationException("Asynchronous after callbacks require ValidateAsync or ValidatedAsync.");
        if (input.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            throw new ArgumentException("Validation input must be a JSON object or array.", nameof(input));
        if (nativeCompilation is not null)
        {
            var typed = nativeInput ?? parent?.NativeRoot ?? JsonData.ConvertJson(input)!;
            return await CompileNativeInput(typed).RunValidationCore(input, verifier, resolvePresence, nestedPath, parent, typed, allowAsync, cancellationToken, resolveCurrentPassword).ConfigureAwait(false);
        }
        var runFields = nestedPath is null ? fields : [new Field(nestedPath.Select(key => new Segment(key, false)).ToArray(), fields.Single().Rules, fields.Single().ConvertsBoolean,
            fields.Single().NativeNumeric, fields.Single().NativeArray, fields.Single().NativeDateFormat, fields.Single().NativePrunableArray)];
        var protectedPath = nestedPath ?? (nativeProtectedAttributes && runFields.Length == 1 ? runFields[0].Path.Select(segment => segment.Name).ToArray() : null);
        var inheritedMessages = parent is not null && nativeProtectedAttributes && protectedPath is not null ? parent.Messages.WithNativeLiteralLabel(protectedPath) : parent?.Messages;
        var run = new ValidationRun(input, runFields, inheritedMessages is null ? messages : inheritedMessages.WithOverrides(messages))
        {
            CancellationToken = cancellationToken,
            NativeLiteralLabelScope = parent is not null && nativeProtectedAttributes && protectedPath is not null,
            NativeRoot = nativeInput ?? parent?.NativeRoot,
            NativeDatabaseStringValue = nativeDatabaseStringValue ?? parent?.NativeDatabaseStringValue,
            PresenceVerifier = verifier ?? presenceVerifier ?? parent?.PresenceVerifier,
            CurrentPasswordVerifier = currentPasswordVerifier ?? parent?.CurrentPasswordVerifier,
            ResolveCurrentPassword = resolveCurrentPassword ?? (parent is null ? null : () => parent.CurrentPasswordVerifier ??= parent.ResolveCurrentPassword?.Invoke()),
            ResolvePresence = resolvePresence ?? (parent is null ? null : () => parent.PresenceVerifier ??= parent.ResolvePresence?.Invoke()),
            Clock = parent is null || clockConfigured ? clock : parent.Clock,
            ResolveNow = parent is not null && !clockConfigured ? () => parent.Now : null,
            TimeZone = parent is null || timeZoneConfigured ? timeZone : parent.TimeZone,
            ActiveUrlResolver = activeUrlResolver ?? parent?.ActiveUrlResolver
        };
        // Laravel appends wildcard expansions after explicit rules, preserving each group's order.
        foreach (var field in runFields.OrderBy(field => field.Path.Any(segment => segment.Wildcard)))
            Visit(field, 0, new string[field.Path.Length], input, run);
        PrepareConditionalRules(run);
        for (var index = 0; index < run.Resolved.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var resolved = run.Resolved[index];
            if (!resolved.Field.Rules.Any(check => check.Custom?.PrepareNative is not null)) continue;
            var rules = resolved.Field.Rules.Select(check => check.Custom?.PrepareNative is { } prepare
                ? check with { Custom = prepare() } : check).ToArray();
            run.Resolved[index] = resolved with { Field = resolved.Field with { Rules = rules } };
        }
        foreach (var resolved in run.Resolved)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (run.IsExcluded(resolved.Path))
            {
                RemoveExcludedPaths(run, [resolved.Path]);
                run.RemovedRules.Add(JsonSerializer.Serialize(resolved.Path));
                continue;
            }
            if (stopOnFirstFailure && run.Errors.Count > 0) break;
            await ValidateFieldCore(resolved.Field, resolved.Path, ReadPath(run.Root, resolved.Path), run, allowAsync, cancellationToken).ConfigureAwait(false);
        }
        if (run.Exclusions.Count > 0) RemoveExcludedPaths(run, run.NativeRoot is null ? run.Exclusions :
            run.Resolved.Where(resolved => run.IsExcluded(resolved.Path)).Select(resolved => resolved.Path).ToArray());
        if (after.Length > 0 || afterAsync.Length > 0)
        {
            var context = new JsonValidationContext(run.Root, run.Errors, rule =>
            {
                var target = runFields.Single();
                var path = target.Path.Select(segment => segment.Name).ToArray();
                var check = new Check(Rule.Custom, Custom: rule, Parameters: [], Name: rule.MessageName ?? "custom", MessageParameters: []);
                ValidateField(new Field(target.Path, [check], false), path, ReadPath(input, path), run);
            });
            foreach (var callback in after) { cancellationToken.ThrowIfCancellationRequested(); callback(context); }
            foreach (var callback in afterAsync)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await callback(context, cancellationToken).ConfigureAwait(false);
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return run;
    }

    public void ValidateOrThrow(JsonElement input)
    {
        var errors = Validate(input);
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    public void ValidateOrThrow(JsonElement input, IPresenceVerifier verifier)
    {
        var errors = Validate(input, verifier);
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    internal static string NormalizeRuleName(string name) => name.Replace("_", "").ToLowerInvariant();

    private static Check ParseRule(string token, IReadOnlyDictionary<string, JsonValidationRule> customRules,
        IReadOnlyDictionary<string, DatabaseRuleSnapshot> databaseRules, IReadOnlyDictionary<string, Func<string, bool>> emailValidators, Func<string, EmailDnsQuery, EmailDnsResponse>? emailDnsResolver)
    {
        var colon = token.IndexOf(':');
        var parsed = ParseRuleCore(token, customRules, databaseRules, emailValidators, emailDnsResolver);
        var rawName = (colon < 0 ? token : token[..colon]).ToLowerInvariant();
        var name = parsed.Kind switch
        {
            Rule.SizeCheck => parsed.Size!.Name,
            Rule.Affix or Rule.Custom => rawName,
            Rule.Membership => parsed.Membership!.Exclude ? "not_in" : "in",
            Rule.BeforeDate => "before", Rule.BeforeOrEqualDate => "before_or_equal",
            Rule.AfterDate => "after", Rule.AfterOrEqualDate => "after_or_equal", Rule.DateEquals => "date_equals",
            Rule.BooleanStrict => "boolean", Rule.IntegerStrict => "integer", Rule.NumericStrict => "numeric",
            Rule.AlphaAscii => "alpha", Rule.AlphaNumAscii => "alpha_num", Rule.AlphaDashAscii => "alpha_dash",
            _ => Regex.Replace(parsed.Kind.ToString(), "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant()
        };
        return parsed with { Name = name, MessageParameters = colon < 0 ? [] : ParseChoiceFields(token[(colon + 1)..]) };
    }

    private static Check ParseRuleCore(string token, IReadOnlyDictionary<string, JsonValidationRule> customRules,
        IReadOnlyDictionary<string, DatabaseRuleSnapshot> databaseRules, IReadOnlyDictionary<string, Func<string, bool>> emailValidators, Func<string, EmailDnsQuery, EmailDnsResponse>? emailDnsResolver)
    {
        var colon = token.IndexOf(':');
        var name = (colon < 0 ? token : token[..colon]).ToLowerInvariant();
        if (name == "current_password") return new Check(Rule.Custom, Custom: CurrentPasswordValidationRule.NativeRule(), Parameters: colon < 0 ? [] : ParseNativeCustomParameters(token[(colon + 1)..]));
        if (name == "email") return new Check(Rule.Email, Email: new EmailRule(colon < 0 ? null : token[(colon + 1)..], emailValidators, emailDnsResolver));
        if (name == "timezone") return new Check(Rule.Timezone, Timezone: TimezoneRule.Parse(colon < 0 ? null : token[(colon + 1)..]));
        if (name == "date_format") return new Check(Rule.DateFormat, DateFormat: new DateFormatRule(colon < 0 ? null : token[(colon + 1)..]));
        Rule? dateComparison = name.Replace("_", "") switch
        {
            "dateequals" => Rule.DateEquals, "before" => Rule.BeforeDate, "beforeorequal" => Rule.BeforeOrEqualDate,
            "after" => Rule.AfterDate, "afterorequal" => Rule.AfterOrEqualDate, _ => null
        };
        if (dateComparison is { } dateKind)
        {
            if (colon < 0) throw new ArgumentException($"Date comparison [{name}] requires a parameter.");
            var parameters = ParseChoiceFields(token[(colon + 1)..]);
            return new Check(dateKind, Others: parameters.Select(parameter => DateComparisonPath(dateKind, parameter ?? "")).ToArray());
        }
        if (name is "exists" or "unique")
        {
            if (colon < 0 && databaseRules.TryGetValue(NormalizeRuleName(name), out var named))
                return new Check(named.Unique ? Rule.Unique : Rule.Exists, Database: DatabaseRule.FromBuilder(named));
            return new Check(name == "exists" ? Rule.Exists : Rule.Unique,
                Database: DatabaseRule.Parse(name == "unique", colon < 0 ? null : token[(colon + 1)..]));
        }
        Rule? conditional = name.Replace("_", "") switch
        {
            "requiredif" => Rule.RequiredIf, "requiredunless" => Rule.RequiredUnless,
            "prohibitedif" => Rule.ProhibitedIf, "prohibitedunless" => Rule.ProhibitedUnless,
            "presentif" => Rule.PresentIf, "presentunless" => Rule.PresentUnless,
            "missingif" => Rule.MissingIf, "missingunless" => Rule.MissingUnless,
            "excludeif" => Rule.ExcludeIf, "excludeunless" => Rule.ExcludeUnless,
            "acceptedif" => Rule.AcceptedIf, "declinedif" => Rule.DeclinedIf,
            _ => null
        };
        if (conditional.HasValue)
        {
            var parameters = colon < 0 ? [] : ParseChoiceFields(token[(colon + 1)..]);
            if (parameters.Length < 2) throw new ArgumentException($"Validation rule {name} requires a reference field and value.");
            return new Check(conditional.Value, Condition: new ValueCondition(ParsePath(parameters[0] ?? ""), parameters[1..]));
        }
        if (name is "exclude_with" or "excludewith" or "exclude_without" or "excludewithout")
        {
            if (colon < 0) throw new ArgumentException($"Validation rule {name} requires a reference field.");
            return new Check(name.Replace("_", "") == "excludewith" ? Rule.ExcludeWith : Rule.ExcludeWithout,
                Others: ParseChoices(token[(colon + 1)..]).Select(ParsePath).ToArray());
        }
        if (name is "required_if_accepted" or "required_if_declined" or "prohibited_if_accepted" or "prohibited_if_declined")
        {
            if (colon < 0) throw new ArgumentException($"Validation rule {name} requires a field name.");
            var kind = name switch
            {
                "required_if_accepted" => Rule.RequiredIfAccepted,
                "required_if_declined" => Rule.RequiredIfDeclined,
                "prohibited_if_accepted" => Rule.ProhibitedIfAccepted,
                _ => Rule.ProhibitedIfDeclined
            };
            return new Check(kind, Others: [ParsePath(ParseChoices(token[(colon + 1)..])[0])]);
        }
        if (name is "required_with" or "required_with_all" or "required_without" or "required_without_all"
            or "present_with" or "present_with_all" or "missing_with" or "missing_with_all" or "prohibits")
        {
            var kind = name switch
            {
                "required_with" => Rule.RequiredWith,
                "required_with_all" => Rule.RequiredWithAll,
                "required_without" => Rule.RequiredWithout,
                "required_without_all" => Rule.RequiredWithoutAll,
                "present_with" => Rule.PresentWith,
                "present_with_all" => Rule.PresentWithAll,
                "missing_with" => Rule.MissingWith,
                "prohibits" => Rule.Prohibits,
                _ => Rule.MissingWithAll
            };
            if (colon < 0 && kind is (Rule.PresentWith or Rule.PresentWithAll or Rule.MissingWith or Rule.MissingWithAll))
                throw new ArgumentException($"Validation rule {name} requires a field name.");
            return new Check(kind, Others: colon < 0 ? [] : ParseChoices(token[(colon + 1)..]).Select(ParsePath).ToArray());
        }
        if (name == "confirmed")
            return new Check(Rule.Confirmed, Others: colon < 0 ? null : [ParsePath(ParseChoices(token[(colon + 1)..])[0])]);
        if (name is "same" or "different")
        {
            if (colon < 0) throw new ArgumentException($"Validation rule {name} requires a field name.");
            return new Check(name == "same" ? Rule.Same : Rule.Different,
                Others: ParseChoices(token[(colon + 1)..]).Select(ParsePath).ToArray());
        }
        if (name == "uuid" && colon >= 0)
        {
            var versions = ParseChoices(token[(colon + 1)..]);
            return new Check(Rule.Uuid, UuidVersion: NativeUuidVersion(versions));
        }
        if (name is "array_keys" or "arraykeys" || name == "array" && colon >= 0)
        {
            if (colon < 0) throw new ArgumentException("Validation rule array_keys requires at least one key.");
            var keys = ParseChoices(token[(colon + 1)..]);
            return new Check(name == "array" ? Rule.Array : Rule.ArrayKeys,
                Keys: keys, Allowed: keys.ToHashSet(StringComparer.Ordinal));
        }
        if (name is "required_array_keys" or "requiredarraykeys")
            return new Check(Rule.RequiredArrayKeys, Keys: colon < 0 ? [] : ParseChoices(token[(colon + 1)..]));
        if (name is "in_array_keys" or "inarraykeys")
            return new Check(Rule.InArrayKeys, Keys: colon < 0 ? [] : ParseChoices(token[(colon + 1)..]));
        if (name == "url")
            return new Check(Rule.Url, Keys: colon < 0 ? [] : ParseChoices(token[(colon + 1)..]));
        if (name == "distinct")
            return new Check(Rule.Distinct, Keys: colon < 0 ? [] : ParseChoices(token[(colon + 1)..]));
        if (name is "gt" or "gte" or "lt" or "lte")
        {
            if (colon < 0) throw new ArgumentException($"Validation rule {name} requires a comparison field or number.");
            var reference = ParseChoices(token[(colon + 1)..])[0];
            return new Check(Enum.Parse<Rule>(name, ignoreCase: true), Keys: [reference], Others: [ParsePath(reference)]);
        }
        if (name is "in_array" or "inarray")
        {
            if (colon < 0) throw new ArgumentException("Validation rule in_array requires a reference field.");
            return new Check(Rule.InArray, Reference: ReferenceMembership.Parse(ParseChoices(token[(colon + 1)..])[0]));
        }
        if (name is "contains" or "doesnt_contain" or "doesntcontain")
            return new Check(name == "contains" ? Rule.Contains : Rule.DoesntContain,
                Content: new ArrayContentRule(name != "contains", colon < 0 ? [] : ParseChoiceFields(token[(colon + 1)..])));
        if (name is "in" or "not_in" or "notin")
            return new Check(Rule.Membership, Membership: new MembershipRule(name != "in", colon < 0 ? [] : ParseChoiceFields(token[(colon + 1)..])));
        if (name is "multiple_of" or "multipleof")
        {
            if (colon < 0) throw new ArgumentException("Validation rule multiple_of requires a divisor.");
            return new Check(Rule.MultipleOf, Keys: ParseChoices(token[(colon + 1)..]));
        }
        if (name == "decimal")
            return new Check(Rule.Decimal, Places: DecimalPlaces.Parse(colon < 0 ? "" : token[(colon + 1)..]));
        if (name is "min" or "max" or "between" or "size" or "digits" or "digits_between" or "min_digits" or "max_digits")
            return new Check(Rule.SizeCheck, SizeLimit.Parse(name, colon < 0 ? "" : token[(colon + 1)..]));
        if (name is "starts_with" or "ends_with" or "doesnt_start_with" or "doesnt_end_with")
            return new Check(Rule.Affix, Affix: new AffixRule(name, colon < 0 ? [] : ParseChoices(token[(colon + 1)..])));
        if (ParseSimpleRule(token) is { } simple) return new Check(simple);
        if (databaseRules.TryGetValue(NormalizeRuleName(name), out var database))
        {
            if (colon >= 0) throw new ArgumentException("Named database rules do not accept inline parameters; configure the builder instead.");
            return new Check(database.Unique ? Rule.Unique : Rule.Exists, Database: DatabaseRule.FromBuilder(database));
        }
        if (customRules.TryGetValue(NormalizeRuleName(name), out var custom))
            return new Check(Rule.Custom, Custom: custom, Parameters: colon < 0 ? [] : ParseChoiceFields(token[(colon + 1)..]));
        throw new ArgumentException($"Unsupported Laravel validation rule [{token}].");
    }

    private static Rule? ParseSimpleRule(string token) => token.ToLowerInvariant() switch
    {
        "active_url" => Rule.ActiveUrl,
        "required" => Rule.Required, "present" => Rule.Present, "filled" => Rule.Filled,
        "string" => Rule.String, "bool" or "boolean" => Rule.Boolean,
        "bool:strict" or "boolean:strict" => Rule.BooleanStrict, "array" => Rule.Array,
        "sometimes" => Rule.Sometimes, "nullable" => Rule.Nullable, "bail" => Rule.Bail,
        "int" or "integer" => Rule.Integer, "int:strict" or "integer:strict" => Rule.IntegerStrict,
        "numeric" => Rule.Numeric, "numeric:strict" => Rule.NumericStrict,
        "hex_color" => Rule.HexColor,
        "date" => Rule.Date,
        "mac_address" => Rule.MacAddress,
        "list" => Rule.List,
        "accepted" => Rule.Accepted, "declined" => Rule.Declined,
        "missing" => Rule.Missing, "prohibited" => Rule.Prohibited,
        "ascii" => Rule.Ascii,
        "lowercase" => Rule.Lowercase, "uppercase" => Rule.Uppercase, "exclude" => Rule.Exclude,
        "base64" => Rule.Base64,
        "json" => Rule.Json,
        "ulid" => Rule.Ulid,
        "uuid" => Rule.Uuid,
        "ip" => Rule.Ip, "ipv4" => Rule.Ipv4, "ipv6" => Rule.Ipv6,
        "alpha" => Rule.Alpha, "alpha:ascii" => Rule.AlphaAscii,
        "alpha_num" or "alphanum" => Rule.AlphaNum, "alpha_num:ascii" or "alphanum:ascii" => Rule.AlphaNumAscii,
        "alpha_dash" or "alphadash" => Rule.AlphaDash, "alpha_dash:ascii" or "alphadash:ascii" => Rule.AlphaDashAscii,
        _ => null
    };

    private static void Visit(Field field, int depth, string[] path, JsonElement value, ValidationRun run)
    {
        run.CancellationToken.ThrowIfCancellationRequested();
        if (depth == field.Path.Length)
        {
            if (field.Path.Any(segment => segment.Wildcard) || field.Rules.Any(check => check.NativeBindingPath?.Any(segment => segment.Wildcard) == true)) run.WildcardAttributes.Add(JsonSerializer.Serialize(path));
            run.Resolved.Add(new ResolvedField(field, (string[])path.Clone()));
            return;
        }

        // PHP's wildcard initializer flattens arrays, leaving native objects opaque.
        // A null projection of an upload must not synthesize missing child attributes.
        if (run.NativeRoot is not null && field.Path.Take(depth).Any(segment => segment.Wildcard) &&
            TryReadNativeValue(run.NativeRoot, path[..depth], out var native) && native is not
            (null or string or bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal or JsonElement) &&
            !Arr.Accessible(native)) return;
        var segment = field.Path[depth];
        void VisitChild(string key, JsonElement child)
        {
            path[depth] = key;
            Visit(field, depth + 1, path, child, run);
        }
        if (!segment.Wildcard)
        {
            VisitChild(segment.Name, Child(value, segment.Name));
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
                VisitChild((index++).ToString(CultureInfo.InvariantCulture), item);
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in value.EnumerateObject())
                VisitChild(property.Name, property.Value);
        }
    }

    private static JsonElement Child(JsonElement parent, string key)
    {
        if (parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out var child))
            return child;
        if (parent.ValueKind == JsonValueKind.Array && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            && index < parent.GetArrayLength() && key == index.ToString(CultureInfo.InvariantCulture))
            return parent[index];
        return default;
    }

    private static void ValidateField(Field field, string[] path, JsonElement value, ValidationRun run) =>
        ValidationExecution.CompleteSynchronously(ValidateFieldCore(field, path, value, run, allowAsync: false, run.CancellationToken));

    private static async ValueTask ValidateFieldCore(Field field, string[] path, JsonElement value, ValidationRun run, bool allowAsync, CancellationToken cancellationToken)
    {
        var root = run.Root;
        var errors = run.Errors;
        var distinctValues = run.DistinctValues;
        var key = string.Join('.', path);
        var kind = value.ValueKind;
        var missing = kind == JsonValueKind.Undefined;
        if (missing && field.Sometimes && !field.Rules.Any(check => IsExclusion(check.Kind)))
            return;
        var blank = IsBlank(value);
        var nullable = kind == JsonValueKind.Null && field.Nullable;
        foreach (var check in field.Rules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Laravel resets comparison-induced numeric classification before each rule.
            run.NumericComparisons.Clear();
            var rule = check.Kind;
            if (IsExclusion(rule))
            {
                if (ShouldExclude(check, field, path, run))
                {
                    run.Exclusions.Add(path);
                    break;
                }
                continue;
            }
            if (missing && field.Sometimes) continue;
            var implicitRule = check.Custom?.IsImplicit == true || rule is Rule.Required or Rule.Filled or Rule.Present or Rule.Accepted or Rule.Declined or Rule.Missing
                or Rule.RequiredWith or Rule.RequiredWithAll or Rule.RequiredWithout or Rule.RequiredWithoutAll
                or Rule.PresentWith or Rule.PresentWithAll or Rule.MissingWith or Rule.MissingWithAll
                or Rule.RequiredIfAccepted or Rule.RequiredIfDeclined or Rule.RequiredIf or Rule.RequiredUnless
                or Rule.PresentIf or Rule.PresentUnless or Rule.MissingIf or Rule.MissingUnless or Rule.AcceptedIf or Rule.DeclinedIf;
            if (!implicitRule && (missing || blank || nullable))
                continue;
            if (rule is Rule.Exists or Rule.Unique && errors.Has(key)) continue;
            if (check.Custom is { } custom)
            {
                var parameters = check.Parameters!;
                if (custom.IsDependent)
                    parameters = parameters.Select(parameter => (string?)string.Join('.',
                        ResolveOtherPath(ParsePath(parameter ?? ""), field, path).Select(part => part.Replace(".", @"\.").Replace("*", @"\*")))).ToArray();
                var nativeValue = ReadNativeValue(run.NativeRoot, path);
                var nativeBinding = check.NativeBindingPath is { } originalPath ? field with { Path = originalPath } : field;
                var context = new JsonFieldValidationContext(key, value, root, parameters, errors,
                    message => run.Messages.Format(check, field, path, value, run, message),
                    child => child.RunValidation(root, nestedPath: path, parent: run).Errors, field.Nullable, nativeValue, run.NativeRoot,
                    (name, message, arguments, messageClass) => FormatNativeFailure(name, message, arguments, nativeValue, field, path, value, run, messageClass),
                    (arguments, dependent) => dependent ? arguments.Select(argument => (string?)string.Join('.', ResolveOtherPath(ParsePath(argument ?? ""), nativeBinding, path)
                        .Select(part => part.Replace(".", @"\.").Replace("*", @"\*")))).ToArray() : arguments,
                    attribute => HasBooleanRule(ParsePath(attribute).Select(segment => segment.Name).ToArray(), run),
                    string.Join('.', path.Select(part => part.Replace(".", @"\.").Replace("*", @"\*"))),
                    (name, arguments) => DateComparisonError(new Check(DateComparisonKind(name), Others: [DateComparisonPath(DateComparisonKind(name), arguments[0] ?? "")], MessageParameters: arguments), field, path, value, run) is null,
                    arguments => NativeDistinctPasses(nativeBinding.Path, key, nativeValue, run.NativeRoot, arguments, run.NativeDistinctValues),
                    () => MarkNativeExclusion(path, run),
                    database =>
                    {
                        var bound = database.Bind(nativeBinding.Path.Select((segment, index) => segment.Wildcard ? path[index] : null).OfType<string>().ToArray());
                        return (bound.Passes(path, nativeValue, attribute => ReadNativeAttribute(run.NativeRoot, attribute),
                            () => run.PresenceVerifier ??= run.ResolvePresence?.Invoke(), run.WildcardAttributes.Contains(JsonSerializer.Serialize(path)),
                            run.NativeDatabaseStringValue), bound.Parameters);
                    }, (name, messageClass) => FormatNativeClassOverride(name, messageClass, nativeValue, field, path, value, run))
                {
                    ResolveCurrentPassword = () => run.CurrentPasswordVerifier ??= run.ResolveCurrentPassword?.Invoke(),
                    ValidateJsonBranch = (child, input) => child.RunValidation(input, parent: run).Errors,
                    ValidateJsonBranchAsync = async (child, input, token) => (await child.RunValidationCore(input, parent: run, cancellationToken: token).ConfigureAwait(false)).Errors,
                    ValidateNativeBranch = (child, input) => child.RunValidation(JsonSerializer.SerializeToElement(input, FileProjectionOptions), parent: run, nativeInput: input).Errors,
                    ValidateNativeBranchAsync = async (child, input, token) => (await child.RunValidationCore(JsonSerializer.SerializeToElement(input, FileProjectionOptions), parent: run, nativeInput: input, cancellationToken: token).ConfigureAwait(false)).Errors,
                    ValidateNestedAsync = async (child, token) => (await child.RunValidationCore(root, nestedPath: path, parent: run, cancellationToken: token).ConfigureAwait(false)).Errors
                };
                var count = errors.Count;
                if (allowAsync) await custom.ApplyAsync(context, cancellationToken).ConfigureAwait(false);
                else custom.Apply(context);
                cancellationToken.ThrowIfCancellationRequested();
                if (run.IsExcluded(path)) break;
                if ((context.HasFailed || errors.Count > count) && (implicitRule || field.Bail)) break;
                continue;
            }
            var error = rule switch
            {
                Rule.Present when missing => "must be present.",
                Rule.Exists or Rule.Unique when !check.Database!.Passes(path, value, run) => "database presence failed.",
                Rule.Timezone when !check.Timezone!.Passes(value) => "must be a valid timezone.",
                Rule.DateFormat when !check.DateFormat!.Passes(value) => "must match the format " + check.DateFormat.Formats[0] + ".",
                Rule.Email when kind != JsonValueKind.String || !check.Email!.Passes(value.GetString()!) => "must be a valid email address.",
                Rule.Date when !IsCalendarDate(value) => "must be a valid date.",
                Rule.DateEquals or Rule.BeforeDate or Rule.BeforeOrEqualDate or Rule.AfterDate or Rule.AfterOrEqualDate => DateComparisonError(check, field, path, value, run),
                Rule.Missing when !missing => "must be missing.",
                Rule.Prohibited when !IsEmpty(value, blank) => "is prohibited.",
                Rule.Prohibits when !IsEmpty(value, blank) => ConditionalFieldError(check, field, path, root, run.Messages),
                Rule.Accepted when Acceptance(value) != true => "must be accepted.",
                Rule.Declined when Acceptance(value) != false => "must be declined.",
                Rule.Required when IsEmpty(value, blank) => "is required.",
                Rule.RequiredIfAccepted or Rule.RequiredIfDeclined when IsEmpty(value, blank) => ConsentError(check, field, path, root, run.Messages),
                Rule.ProhibitedIfAccepted or Rule.ProhibitedIfDeclined when !IsEmpty(value, blank) => ConsentError(check, field, path, root, run.Messages),
                Rule.RequiredWith or Rule.RequiredWithAll or Rule.RequiredWithout or Rule.RequiredWithoutAll
                    when IsEmpty(value, blank) => ConditionalFieldError(check, field, path, root, run.Messages),
                Rule.PresentWith or Rule.PresentWithAll when missing => ConditionalFieldError(check, field, path, root, run.Messages),
                Rule.MissingWith or Rule.MissingWithAll when !missing => ConditionalFieldError(check, field, path, root, run.Messages),
                Rule.Filled when !missing && IsEmpty(value, blank) => "must have a value.",
                Rule.String when kind != JsonValueKind.String => "must be a string.",
                Rule.Json when kind != JsonValueKind.True && !Str.IsJson(TextOrNumber(value)) =>
                    "must be a valid JSON string.",
                Rule.ActiveUrl when kind != JsonValueKind.String || !ActiveUrlValidationRule.Check(value.GetString()!, run.ActiveUrlResolver) => "must be a valid URL.",
                Rule.Url when kind != JsonValueKind.String || !Str.IsUrl(value.GetString(), check.Keys!) => "must be a valid URL.",
                Rule.Membership when !check.Membership!.Passes(value, field.Array) => "is invalid.",
                Rule.Distinct when !DistinctPasses(check.DistinctPath ?? field.Path, key, value, root, check.Keys!, distinctValues) => "has a duplicate value.",
                Rule.InArray when !check.Reference!.Passes(value, root) => $"must exist in {run.Messages.Display(check.Reference.Path.Select(segment => segment.Name).ToArray())}.",
                Rule.RequiredIf or Rule.RequiredUnless or Rule.ProhibitedIf or Rule.ProhibitedUnless or Rule.PresentIf or Rule.PresentUnless
                    or Rule.MissingIf or Rule.MissingUnless or Rule.AcceptedIf or Rule.DeclinedIf => ValueConditionError(check, field, path, value, run),
                Rule.Ulid when kind != JsonValueKind.String || !Str.IsUlid(value.GetString()) => "must be a valid ULID.",
                Rule.Uuid when kind != JsonValueKind.String || !Str.IsUuid(value.GetString(), check.UuidVersion) =>
                    "must be a valid UUID.",
                Rule.Ip or Rule.Ipv4 or Rule.Ipv6 when !IsIpAddress(value, rule) =>
                    rule == Rule.Ip ? "must be a valid IP address." :
                    rule == Rule.Ipv4 ? "must be a valid IPv4 address." : "must be a valid IPv6 address.",
                Rule.Base64 when kind != JsonValueKind.String || !IsCanonicalBase64(value.GetString()!) =>
                    "must be a valid Base64 string.",
                Rule.Alpha or Rule.AlphaAscii when !IsAlphabetic(value, rule) =>
                    "must only contain letters.",
                Rule.AlphaNum or Rule.AlphaNumAscii when !IsAlphabetic(value, rule) =>
                    "must only contain letters and numbers.",
                Rule.AlphaDash or Rule.AlphaDashAscii when !IsAlphabetic(value, rule) =>
                    "must only contain letters, numbers, dashes, and underscores.",
                Rule.Ascii when kind != JsonValueKind.String || !Str.IsAscii(value.GetString()) =>
                    "must only contain single-byte alphanumeric characters and symbols.",
                Rule.Contains or Rule.DoesntContain when !check.Content!.Passes(value) => check.Content.ErrorFor(candidate => run.Messages.Value(path, candidate)),
                Rule.MultipleOf when !IsMultipleOf(value, check.Keys![0]) => $"must be a multiple of {check.Keys![0]}.",
                Rule.Lowercase when kind != JsonValueKind.String || !UnicodeCase.IsUnchanged(value.GetString()!, upper: false) => "must be lowercase.",
                Rule.Uppercase when kind != JsonValueKind.String || !UnicodeCase.IsUnchanged(value.GetString()!, upper: true) => "must be uppercase.",
                Rule.HexColor when kind != JsonValueKind.String || !HexColorPattern().IsMatch(value.GetString()!) =>
                    "must be a valid hexadecimal color.",
                Rule.MacAddress when kind != JsonValueKind.String || !MacAddressPattern().IsMatch(value.GetString()!) =>
                    "must be a valid MAC address.",
                Rule.Array when kind is not (JsonValueKind.Array or JsonValueKind.Object) => "must be an array.",
                Rule.Array when check.Allowed is not null && !HasOnlyKeys(value, check.Allowed) => "must be an array.",
                Rule.ArrayKeys when !HasOnlyKeys(value, check.Allowed!) =>
                    $"must only contain the following keys: {string.Join(", ", check.Keys!.Select(candidate => run.Messages.Value(path, candidate)))}.",
                Rule.InArrayKeys when !check.Keys!.Any(k => VisibleArrayKey(k) && Child(value, k).ValueKind != JsonValueKind.Undefined) =>
                    $"must contain at least one of the following keys: {string.Join(", ", check.Keys!.Select(candidate => run.Messages.Value(path, candidate)))}.",
                Rule.RequiredArrayKeys when kind is not (JsonValueKind.Array or JsonValueKind.Object)
                    || check.Keys!.Any(k => !VisibleArrayKey(k) || Child(value, k).ValueKind == JsonValueKind.Undefined) =>
                    $"must contain entries for: {string.Join(", ", check.Keys!.Select(candidate => run.Messages.Value(path, candidate)))}.",
                Rule.List when !IsList(value) => "must be a list.",
                Rule.Boolean or Rule.BooleanStrict when !IsBoolean(value, rule == Rule.BooleanStrict) => "must be true or false.",
                Rule.Integer or Rule.IntegerStrict when !IsInteger(value, rule == Rule.IntegerStrict) => "must be an integer.",
                Rule.Numeric or Rule.NumericStrict when !IsNumeric(value, rule == Rule.NumericStrict) => "must be a number.",
                Rule.SizeCheck => check.Size!.ErrorFor(field, value, run.IsNumeric(field)),
                Rule.Gt or Rule.Gte or Rule.Lt or Rule.Lte => CompareSizes(check, field, path, value, run),
                Rule.Same or Rule.Different or Rule.Confirmed => CompareFields(check, field, path, value, root, run.Messages),
                Rule.Decimal => check.Places!.ErrorFor(value),
                Rule.Affix => check.Affix!.ErrorFor(value, candidate => run.Messages.Value(path, candidate)),
                _ => null
            };
            if (error is null)
                continue;
            errors.Add(key, run.Messages.Format(check, field, path, value, run, rule is Rule.Membership or Rule.Exists
                ? "The selected :attribute is invalid." : rule == Rule.Unique ? "The :attribute has already been taken." : "The :attribute field " + error));
            if (implicitRule || field.Bail)
                break;
        }
    }

    [GeneratedRegex("^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")]
    private static partial Regex HexColorPattern();

    [GeneratedRegex(@"\A(?:[0-9a-fA-F]{2}(?<sep>[:-])(?:[0-9a-fA-F]{2}\k<sep>){4}[0-9a-fA-F]{2}|(?:[0-9a-fA-F]{4}\.){2}[0-9a-fA-F]{4})\z")]
    private static partial Regex MacAddressPattern();

    private static bool IsAlphabetic(JsonElement value, Rule rule)
    {
        var allowNumbers = rule is not (Rule.Alpha or Rule.AlphaAscii);
        var text = allowNumbers || value.ValueKind == JsonValueKind.String ? TextOrNumber(value) : null;
        return text is not null && IsAlphabeticText(text, rule);
    }
    private static bool IsAlphabeticText(string text, Rule rule)
    {
        var allowNumbers = rule is not (Rule.Alpha or Rule.AlphaAscii);
        var allowDashes = rule is Rule.AlphaDash or Rule.AlphaDashAscii;
        var ascii = rule is Rule.AlphaAscii or Rule.AlphaNumAscii or Rule.AlphaDashAscii;
        foreach (var rune in text.EnumerateRunes())
        {
            if (ascii && !rune.IsAscii) return false;
            var flags = UnicodeTextProperties.Flags(rune.Value);
            if (allowNumbers && (flags & 2) != 0) continue;
            if (allowDashes && rune.Value is '-' or '_') continue;
            if ((flags & 1) == 0) return false;
        }
        return true;
    }

    // Laravel protects these input keys before applying the non-dependent array-key rules.
    internal static bool VisibleArrayKey(string key) => key.IndexOfAny(['.', '*']) < 0;
    private static bool HasOnlyKeys(JsonElement value, HashSet<string> allowed) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().All(property => VisibleArrayKey(property.Name) && allowed.Contains(property.Name)),
        JsonValueKind.Array => Enumerable.Range(0, value.GetArrayLength())
            .All(index => allowed.Contains(index.ToString(CultureInfo.InvariantCulture))),
        _ => false
    };

    private static bool IsIpAddress(JsonElement value, Rule rule)
    {
        return value.ValueKind == JsonValueKind.String && IsIpText(value.GetString()!, rule);
    }
    private static bool IsIpText(string text, Rule rule)
    {
        if (text.AsSpan().ContainsAnyExcept("0123456789abcdefABCDEF:.") || !IPAddress.TryParse(text, out var ip))
            return false;
        if (ip.AddressFamily == AddressFamily.InterNetwork)
            return rule != Rule.Ipv6 && ip.ToString() == text;
        if (rule == Rule.Ipv4) return false;
        if (!text.Contains('.')) return true;
        var tail = text[(text.LastIndexOf(':') + 1)..];
        return IPAddress.TryParse(tail, out var ipv4) && ipv4.ToString() == tail;
    }

    private static bool IsCanonicalBase64(string text)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        if (text.Length == 0 || text.Length % 4 != 0) return false;
        var padding = text.EndsWith("==", StringComparison.Ordinal) ? 2 : text.EndsWith('=') ? 1 : 0;
        var digits = text.AsSpan(0, text.Length - padding);
        if (digits.ContainsAnyExcept(alphabet)) return false;

        // Unused bits in the final sextet must be zero for a canonical encoding.
        var unusedBits = (1 << (2 * padding)) - 1;
        return (alphabet.IndexOf(digits[^1]) & unusedBits) == 0;
    }

    private static bool IsList(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array) return true;
        if (value.ValueKind != JsonValueKind.Object) return false;

        // PHP decodes JSON object names into array keys. Repeated keys retain their position.
        var next = 0;
        foreach (var property in value.EnumerateObject())
        {
            var key = property.Name;
            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                || index > next || key != index.ToString(CultureInfo.InvariantCulture)) return false;
            if (index == next) next++;
        }
        return true;
    }

    internal static bool IsBlankValue(JsonElement value) => IsEmpty(value, IsBlank(value));

    private static bool IsBlank(JsonElement value) => value.ValueKind == JsonValueKind.String
        && value.GetString()!.AsSpan().Trim(" \t\n\r\0\v").IsEmpty;

    private static bool IsEmpty(JsonElement value, bool blank) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => true,
        JsonValueKind.Array => value.GetArrayLength() == 0,
        JsonValueKind.Object => !value.EnumerateObject().Any(),
        _ => blank
    };

    private static bool? Acceptance(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var integer) && integer is 0 or 1 => integer == 1,
        JsonValueKind.String => value.GetString() switch
        {
            "on" or "yes" or "true" or "1" => true,
            "off" or "no" or "false" or "0" => false,
            _ => null
        },
        _ => null
    };

    private static bool IsBoolean(JsonElement value, bool strict) => value.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => true,
        JsonValueKind.Number when !strict => value.TryGetInt64(out var integer) && integer is 0 or 1,
        JsonValueKind.String when !strict => value.GetString() is "0" or "1",
        _ => false
    };
}
