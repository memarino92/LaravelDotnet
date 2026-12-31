namespace LaravelDotnet.Validation;

/// <summary>Uses a PHP-delimited PCRE pattern, preserving pipes and other pattern characters.</summary>
public sealed class PcreRegexValidationRule : INativeStringRule
{
    private readonly string pattern;
    private readonly bool negate;
    public PcreRegexValidationRule(string pattern, bool negate = false)
    { ArgumentNullException.ThrowIfNull(pattern); this.pattern = pattern; this.negate = negate; }
    public override string ToString() => (negate ? "not_regex:" : "regex:") + pattern;
}
