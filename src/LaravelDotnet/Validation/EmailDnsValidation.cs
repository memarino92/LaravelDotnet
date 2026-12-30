using System.Globalization;

namespace LaravelDotnet.Validation;

/// <summary>The two DNS queries used by Laravel's email DNS policy.</summary>
public enum EmailDnsQuery { AddressAndMailExchange, IPv6Address }

/// <summary>A DNS record's validation-relevant fields. MX targets use the DNS spelling, including a null-MX dot.</summary>
public sealed record EmailDnsRecord(string? Type, string? Target = null);

/// <summary>A resolver response; resolution failures should set HasError rather than throw.</summary>
public sealed record EmailDnsResponse(IReadOnlyList<EmailDnsRecord> Records, bool HasError = false);

// Adapts Egulias DNSCheckValidation; see LICENSE.egulias.md.
internal static class EmailDnsValidation
{
    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
        { "test", "example", "invalid", "localhost", "local", "intranet", "internal", "private", "corp", "home", "lan" };

    internal static bool Passes(string email, Func<string, EmailDnsQuery, EmailDnsResponse> resolver)
    {
        var host = email[(email.LastIndexOf('@') + 1)..];
        var parts = host.Split('.');
        if (parts.Length <= 1 || Reserved.Contains(parts[^1])) return false;
        try { host = new IdnMapping().GetAscii(host).TrimEnd('.').ToLowerInvariant(); }
        catch (ArgumentException) { return false; }
        parts = host.Split('.');
        // Egulias checks the registrable suffix first, then progressively deeper hosts.
        for (var index = parts.Length - 2; index >= 0; index--)
        {
            var candidate = string.Join('.', parts, index, parts.Length - index);
            var primary = resolver(candidate, EmailDnsQuery.AddressAndMailExchange);
            if (primary.HasError) continue;
            var ipv6 = resolver(candidate, EmailDnsQuery.IPv6Address);
            var records = ipv6.HasError ? primary.Records.ToArray() : primary.Records.Concat(ipv6.Records).ToArray();
            if (records.Length == 0) continue;
            var hasRealMx = records.Any(record => record.Type == "MX" && !NullMx(record));
            if (records.All(record => record.Type is not null && (record.Type != "MX" || hasRealMx || !NullMx(record)))) return true;
        }
        return false;
    }
    private static bool NullMx(EmailDnsRecord record) => string.IsNullOrEmpty(record.Target) || record.Target is "." or "0";
}
