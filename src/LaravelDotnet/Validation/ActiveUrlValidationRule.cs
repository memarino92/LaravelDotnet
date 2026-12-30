using System.Globalization;
using System.Text.Json;

namespace LaravelDotnet.Validation;

/// <summary>Checks a PHP-style URL host using an application's A/AAAA lookup adapter.</summary>
public sealed class ActiveUrlValidationRule
{
    private readonly Func<string, bool> resolver;
    public ActiveUrlValidationRule(Func<string, bool> resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        this.resolver = resolver;
    }
    public bool Passes(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Check(value, resolver);
    }
    public JsonValidationRule ToJsonRule() => new(context =>
    {
        if (context.Value.ValueKind != JsonValueKind.String || !Passes(context.Value.GetString()!))
            context.Fail("The :attribute field must be a valid URL.");
    }) { MessageName = "active_url" };

    internal static bool Check(string value, Func<string, bool>? resolver)
    {
        var host = Host(value);
        if (host is null or "" or "0") return false;
        if (resolver is null) throw new InvalidOperationException("Configure ActiveUrlResolver before checking active_url hosts.");
        try { return resolver(host + "."); }
        catch (Exception) { return false; }
    }

    // parse_url host extraction deliberately does not impose the separate url rule's syntax.
    private static string? Host(string value)
    {
        string authority;
        if (value.StartsWith("//", StringComparison.Ordinal)) authority = value[2..];
        else
        {
            var colon = value.IndexOf(':');
            if (colon < 1) return null;
            var scheme = value.AsSpan(0, colon);
            if (!scheme.ContainsAnyExcept("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+.-") && value.AsSpan(colon + 1).StartsWith("//"))
            {
                if (scheme.Equals("file", StringComparison.OrdinalIgnoreCase) && value.AsSpan(colon + 3).StartsWith('/')) return null;
                authority = value[(colon + 3)..];
            }
            else
            {
                // PHP also recognizes a bare host followed by a numeric port.
                var end = value.AsSpan(colon + 1).IndexOfAny('/', '?', '#');
                var port = end < 0 ? value[(colon + 1)..] : value.Substring(colon + 1, end);
                if (port.Length == 0 || port.AsSpan().ContainsAnyExcept("0123456789")) return null;
                authority = value;
            }
        }
        var boundary = authority.AsSpan().IndexOfAny('/', '?', '#');
        if (boundary >= 0) authority = authority[..boundary];
        var at = authority.LastIndexOf('@');
        if (at >= 0) authority = authority[(at + 1)..];
        var lastColon = authority.LastIndexOf(':');
        var bracketEnd = authority.StartsWith('[') ? authority.IndexOf(']') : -1;
        if (lastColon >= 0 && (bracketEnd < 0 || lastColon > bracketEnd))
        {
            var port = authority[(lastColon + 1)..];
            if (port.Length > 0 && (port.AsSpan().ContainsAnyExcept("0123456789") || !int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number > 65535)) return null;
            authority = authority[..lastColon];
        }
        return string.Concat(authority.Select(character => character < 32 || character == 127 ? '_' : character));
    }
}
