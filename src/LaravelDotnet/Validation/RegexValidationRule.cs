using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Applies a .NET regular expression with Laravel regex/not_regex scalar and message semantics.</summary>
public sealed class RegexValidationRule
{
    private readonly Regex pattern;
    private readonly bool negate;

    public RegexValidationRule(Regex pattern, bool negate = false)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        this.pattern = pattern;
        this.negate = negate;
    }

    public RegexValidationRule(string pattern, bool negate = false, RegexOptions options = RegexOptions.CultureInvariant,
        TimeSpan? timeout = null) : this(new Regex(pattern, options, timeout ?? TimeSpan.FromSeconds(1)), negate) { }

    /// <summary>Tests strings and numbers. Other value types fail even for a negated expression.</summary>
    public bool Passes(object? value)
    {
        if (value is JsonElement json)
        {
            if (json.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) return false;
            value = JsonData.ConvertJson(json);
        }
        if (value is not (string or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal))
            return false;
        try { return pattern.IsMatch(Str.StringValue(value)) != negate; }
        catch (RegexMatchTimeoutException) { return false; }
    }

    public JsonValidationRule ToJsonRule() => new(context =>
    {
        if (!Passes(context.Value)) context.Fail("The :attribute field format is invalid.");
    }) { MessageName = negate ? "not_regex" : "regex" };
}
