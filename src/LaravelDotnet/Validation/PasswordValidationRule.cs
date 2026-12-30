using System.Text.Json;
using System.Text;
using System.Globalization;

namespace LaravelDotnet.Validation;

/// <summary>A composable local password policy. Does not query a breach service.</summary>
public sealed class PasswordValidationRule(int minimum = 8)
{
    private readonly int minimum = Math.Max(1, minimum);
    private int? maximum;
    private bool mixedCase, letters, numbers, symbols;

    public static PasswordValidationRule Min(int minimum) => new(minimum);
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
        var declaration = "string|min:" + minimum.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (maximum is not null and not 0) declaration += "|max:" + maximum.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var check in checks) declaration += "|password_" + check.Name;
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
        });
        return new JsonValidationRule(context =>
        {
            using var input = JsonDocument.Parse("{\"password\":" + context.Value.GetRawText() + "}");
            foreach (var message in child.Validate(input.RootElement).All()) context.Fail(message);
        }) { MessageName = "password" };
    }
}
