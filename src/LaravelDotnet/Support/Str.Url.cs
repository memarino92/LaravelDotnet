using System.Collections.Frozen;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Support;

public static partial class Str
{
    // Laravel Str::isUrl, derived from Symfony UrlValidator. See LICENSE.symfony.md.
    private static readonly Regex UrlPattern = new("""
        ^ (?<scheme>[a-z0-9+.\-]+) ://
        ( (?:(?:[_.\p{L}\p{N}-]|%[0-9a-f]{2})+:)? (?:[_.\p{L}\p{N}-]|%[0-9a-f]{2})+ @ )?
        ( (?:(?:[\p{L}\p{N}\p{S}\p{M}_-]+\.)+(?:xn--[a-z0-9-]+|[\p{L}\p{N}\p{M}]+)|[a-z0-9_-]+)\.?
          | (?<ipv6>\[[0-9a-f:.]+\]) )
        (:[0-9]+)?
        (?:/ (?:[\p{L}\p{N}\-._~!$&'()*+,;=:@]|%[0-9a-f]{2})* )*
        (?:\? (?:[\p{L}\p{N}\-._~!$&'\[\]()*+,;=:@/?]|%[0-9a-f]{2})* )?
        (?:\# (?:[\p{L}\p{N}\-._~!$&'()*+,;=:@/?]|%[0-9a-f]{2})* )? $
        """, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));
    private static readonly FrozenSet<string> UrlProtocols = LoadUrlProtocols();

    public static bool IsUrl(object? value, params string[] protocols)
    {
        ArgumentNullException.ThrowIfNull(protocols);
        if (value is not string text) return false;
        var candidate = NormalizeUrlScalars(text);
        if (candidate is null) return false;
        Match match;
        try { match = UrlPattern.Match(candidate); }
        catch (RegexMatchTimeoutException) { return false; }
        if (!match.Success) return false;
        var scheme = match.Groups["scheme"].Value;
        if (!(protocols.Length == 0 ? UrlProtocols.Contains(scheme) : protocols.Contains(scheme, StringComparer.OrdinalIgnoreCase))) return false;
        if (!match.Groups["ipv6"].Success) return true;
        var host = match.Groups["ipv6"].Value[1..^1];
        if (!IPAddress.TryParse(host, out var address) || address.AddressFamily != AddressFamily.InterNetworkV6) return false;
        if (!host.Contains('.')) return true;
        var tail = host[(host.LastIndexOf(':') + 1)..];
        return IPAddress.TryParse(tail, out var ipv4) && ipv4.AddressFamily == AddressFamily.InterNetwork && ipv4.ToString() == tail;
    }

    private static FrozenSet<string> LoadUrlProtocols()
    {
        using var source = typeof(Str).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UrlProtocols")!;
        return JsonSerializer.Deserialize<string[]>(source)!.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    // .NET regex categories operate on UTF-16 chars; PHP's /u categories operate on Unicode scalars.
    // Substitute non-ASCII category representatives so supplementary scalars retain their category
    // without accidentally matching ASCII-only schemes, ports, single-level hosts or IPv6 hex.
    private static string? NormalizeUrlScalars(string text)
    {
        if (!text.Any(char.IsSurrogate)) return text;
        var normalized = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            if (!char.IsSurrogate(text[index])) { normalized.Append(text[index]); continue; }
            if (!Rune.TryGetRuneAt(text, index, out var rune)) return null;
            index++;
            normalized.Append(Rune.GetUnicodeCategory(rune) switch
            {
                UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                    or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter => '\u03bb',
                UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber => '\u0661',
                UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark => '\u0301',
                UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol => '\u20ac',
                _ => '\uffff'
            });
        }
        return normalized.ToString();
    }
}
