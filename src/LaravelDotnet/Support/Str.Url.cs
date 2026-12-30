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
        var separator = text.IndexOf("://", StringComparison.Ordinal);
        if (separator < 0) return false;
        if (protocols.Length == 0)
        {
            var scheme = NormalizeUrlScalars(text[..separator]);
            return scheme is not null && UrlProtocols.Contains(scheme) && UrlStructureMatches(text, separator);
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (separator >= 0 && watch.Elapsed < TimeSpan.FromSeconds(1))
        {
            if (UrlStructureMatches(text, separator) && UrlProtocolMatches(text, separator, protocols, TimeSpan.FromSeconds(1) - watch.Elapsed)) return true;
            separator = text.IndexOf("://", separator + 3, StringComparison.Ordinal);
        }
        return false;
    }
    private static bool UrlStructureMatches(string text, int separator)
    {
        var candidate = NormalizeUrlScalars("http" + text[separator..]);
        if (candidate is null) return false;
        Match match;
        try { match = UrlPattern.Match(candidate); }
        catch (RegexMatchTimeoutException) { return false; }
        if (!match.Success) return false;
        if (!match.Groups["ipv6"].Success) return true;
        var host = match.Groups["ipv6"].Value[1..^1];
        if (!IPAddress.TryParse(host, out var address) || address.AddressFamily != AddressFamily.InterNetworkV6) return false;
        if (!host.Contains('.')) return true;
        var tail = host[(host.LastIndexOf(':') + 1)..];
        return IPAddress.TryParse(tail, out var ipv4) && ipv4.AddressFamily == AddressFamily.InterNetwork && ipv4.ToString() == tail;
    }
    private static bool UrlProtocolMatches(string text, int separator, string[] protocols, TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero) return false;
        try
        {
            // Keep anchors/lookarounds in the original URL context while requiring this delimiter.
            var remainder = (text.Length - separator - 3).ToString(CultureInfo.InvariantCulture);
            return Regex.IsMatch(text, @"\A(" + string.Join('|', protocols) + @")://(?=[\s\S]{" + remainder + @"}\z)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace, timeout);
        }
        catch (ArgumentException) { return false; }
        catch (RegexMatchTimeoutException) { return false; }
    }

    private static FrozenSet<string> LoadUrlProtocols()
    {
        using var source = typeof(Str).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UrlProtocols")!;
        return JsonSerializer.Deserialize<string[]>(source)!.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    // Substitute representatives from pinned PCRE categories for all non-ASCII scalars.
    // This avoids host Unicode-version differences as well as UTF-16 regex categories.
    // Non-ASCII representatives retain their category
    // without accidentally matching ASCII-only schemes, ports, single-level hosts or IPv6 hex.
    private static string? NormalizeUrlScalars(string text)
    {
        if (text.All(char.IsAscii)) return text;
        var normalized = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            if (char.IsAscii(text[index])) { normalized.Append(text[index]); continue; }
            if (!Rune.TryGetRuneAt(text, index, out var rune)) return null;
            index += rune.Utf16SequenceLength - 1;
            if (UnicodeTextProperties.AsciiCaseEquivalent(rune.Value) is > 0 and var equivalent)
            { normalized.Append((char)equivalent); continue; }
            var flags = UnicodeTextProperties.Flags(rune.Value);
            normalized.Append(flags switch
            {
                _ when (flags & 16) != 0 => '\u03bb',
                _ when (flags & 2) != 0 => '\u0661',
                _ when (flags & 32) != 0 => '\u0301',
                _ when (flags & 64) != 0 => '\u20ac',
                _ => '\uffff'
            });
        }
        return normalized.ToString();
    }
}
