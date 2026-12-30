using System.Text.Json;
using System.Text;
using System.Globalization;

namespace LaravelDotnet.Validation;

/// <summary>A composable password policy with an optional application compromise verifier.</summary>
public sealed class PasswordValidationRule(int minimum = 8)
{
    private static object? defaultPolicy;
    private bool required, sometimes;
    /// <summary>Gets the configured policy, or a fresh eight-character policy.</summary>
    public static PasswordValidationRule Default() => Volatile.Read(ref defaultPolicy) switch
    {
        Func<PasswordValidationRule?> factory => factory() ?? new(),
        PasswordValidationRule policy => policy,
        _ => new()
    };
    public static PasswordValidationRule Defaults() => Default();
    public static void Defaults(PasswordValidationRule policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        Volatile.Write(ref defaultPolicy, policy);
    }
    public static void Defaults(Func<PasswordValidationRule?> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Volatile.Write(ref defaultPolicy, factory);
    }
    /// <summary>Restores the unconfigured eight-character default.</summary>
    public static void ResetDefaults() => Volatile.Write(ref defaultPolicy, null);
    public static PasswordValidationRule Required() { var policy = Default(); policy.required = true; return policy; }
    public static PasswordValidationRule Sometimes() { var policy = Default(); policy.sometimes = true; return policy; }

    private readonly int minimum = Math.Max(1, minimum);
    private int? maximum;
    private Func<string, int, bool>? compromiseVerifier;
    private int compromiseThreshold;
    private bool mixedCase, letters, numbers, symbols;

    public static PasswordValidationRule Min(int minimum) => new(minimum);
    /// <summary>Checks an application verifier after local validation succeeds. True means uncompromised.</summary>
    public PasswordValidationRule Uncompromised(Func<string, int, bool> verifier, int threshold = 0)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        compromiseVerifier = verifier;
        compromiseThreshold = threshold;
        return this;
    }
    public PasswordValidationRule Max(int maximum) { this.maximum = maximum; return this; }
    public PasswordValidationRule MixedCase() { mixedCase = true; return this; }
    public PasswordValidationRule Letters() { letters = true; return this; }
    public PasswordValidationRule Numbers() { numbers = true; return this; }
    public PasswordValidationRule Symbols() { symbols = true; return this; }
    public PasswordValidationRule When(bool condition, Action<PasswordValidationRule> callback, Action<PasswordValidationRule>? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (condition) callback(this); else fallback?.Invoke(this);
        return this;
    }
    public PasswordValidationRule Unless(bool condition, Action<PasswordValidationRule> callback, Action<PasswordValidationRule>? fallback = null) =>
        When(!condition, callback, fallback);

    /// <summary>Renders Laravel's passwordrules hint string for browser password generation.</summary>
    public string ToPasswordRulesString()
    {
        var hints = new List<string> { "minlength: " + minimum.ToString(CultureInfo.InvariantCulture) };
        if (maximum is not null and not 0) hints.Add("maxlength: " + maximum.Value.ToString(CultureInfo.InvariantCulture));
        if (mixedCase)
        {
            hints.Add("required: lower");
            hints.Add("required: upper");
        }
        else if (letters) hints.Add("required: lower");
        if (numbers) hints.Add("required: digit");
        if (symbols) hints.Add("required: special");
        return string.Join("; ", hints) + ";";
    }

    private static bool HasMixedCase(string text)
    {
        var lower = false;
        var upper = false;
        foreach (var rune in text.EnumerateRunes())
        {
            // Laravel's mixed-case expression does not match across LF boundaries.
            if (rune.Value == '\n') { lower = upper = false; continue; }
            lower |= Rune.GetUnicodeCategory(rune) == UnicodeCategory.LowercaseLetter;
            upper |= Rune.GetUnicodeCategory(rune) == UnicodeCategory.UppercaseLetter;
            if (lower && upper) return true;
        }
        return false;
    }

    private static bool HasSymbol(string text) => text.EnumerateRunes().Any(rune => Rune.GetUnicodeCategory(rune) is
        UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or
        UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol or
        UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation or
        UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation);

    /// <summary>Snapshots the policy. Optional configuration customizes its child validator's messages.</summary>
    public JsonValidationRule ToJsonRule(Action<JsonValidationOptions>? configure = null)
    {
        var checks = new List<(string Name, Func<string, bool> Passes, string Message)>();
        if (mixedCase) checks.Add(("mixed", HasMixedCase, "must contain at least one uppercase and one lowercase letter."));
        if (letters) checks.Add(("letters", text => text.EnumerateRunes().Any(Rune.IsLetter), "must contain at least one letter."));
        if (symbols) checks.Add(("symbols", HasSymbol, "must contain at least one symbol."));
        if (numbers) checks.Add(("numbers", text => text.EnumerateRunes().Any(Rune.IsNumber), "must contain at least one number."));
        var isRequired = required;
        var declaration = (required ? "required|" : "") + (sometimes ? "sometimes|" : "") + "string|min:" + minimum.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (maximum is not null and not 0) declaration += "|max:" + maximum.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var check in checks) declaration += "|password_" + check.Name;
        var verifier = compromiseVerifier;
        var threshold = compromiseThreshold;
        JsonValidator? breach = null;
        var child = new JsonValidator(new Dictionary<string, string> { ["password"] = declaration }, options =>
        {
            options.Attributes["password"] = ":attribute";
            foreach (var check in checks)
            {
                options.CustomRules["password_" + check.Name] = new JsonValidationRule(context =>
                {
                    if (context.Value.ValueKind != JsonValueKind.String) return;
                    if (check.Passes(context.Value.GetString()!)) return;
                    context.Fail("The :attribute field " + check.Message);
                }) { MessageName = "password." + check.Name };
            }
            configure?.Invoke(options);
            if (verifier is not null)
            {
                breach = new JsonValidator(new Dictionary<string, string> { ["password"] = "compromise" }, target =>
                {
                    target.CustomRules["compromise"] = new JsonValidationRule(context =>
                    {
                        if (!verifier(context.Value.GetString()!, threshold))
                            context.Fail("The given :attribute has appeared in a data leak. Please choose a different :attribute.");
                    }) { MessageName = "password.uncompromised" };
                    foreach (var pair in options.Messages) target.Messages[pair.Key] = pair.Value;
                    foreach (var pair in options.Attributes) target.Attributes[pair.Key] = pair.Value;
                    foreach (var pair in options.Values) target.Values[pair.Key] = pair.Value;
                    foreach (var pair in options.Replacers) target.Replacers[pair.Key] = pair.Value;
                });
            }
        });
        return new JsonValidationRule(context =>
        {
            using var input = JsonDocument.Parse(context.Value.ValueKind == JsonValueKind.Undefined ? "{}" : "{\"password\":" + context.Value.GetRawText() + "}");
            var errors = child.Validate(input.RootElement);
            if (errors.Count == 0 && breach is not null) errors = breach.Validate(input.RootElement);
            foreach (var message in errors.All()) context.Fail(message);
        }, implicitRule: isRequired) { MessageName = "password" };
    }
}
