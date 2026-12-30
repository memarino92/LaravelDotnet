namespace LaravelDotnet.Validation;

/// <summary>Composes the supported Laravel email syntax validation modes.</summary>
public sealed class EmailValidationRule
{
    private bool rfc, strict, filter, unicodeFilter;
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
    private string[] Modes() => new[] { rfc ? "rfc" : null, strict ? "strict" : null, filter ? "filter" : null, unicodeFilter ? "filter_unicode" : null }
        .OfType<string>().ToArray();
    public bool Passes(string value) { ArgumentNullException.ThrowIfNull(value); return EmailSyntax.Check(value, Modes()); }
    public JsonValidationRule ToJsonRule()
    {
        var modes = Modes();
        return new JsonValidationRule(context =>
        {
            if (context.Value.ValueKind != System.Text.Json.JsonValueKind.String || !EmailSyntax.Check(context.Value.GetString()!, modes))
                context.Fail("The :attribute field must be a valid email address.");
        }) { MessageName = "email" };
    }
    public override string ToString() => Modes() is { Length: > 0 } modes ? "email:" + string.Join(',', modes) : "email";
}
