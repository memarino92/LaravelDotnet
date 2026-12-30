using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace LaravelDotnet.Validation;

// Adapts Laravel/Egulias syntax and warning contracts; see LICENSE.egulias.md.
internal static class EmailSyntax
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly string[] DefaultModes = ["rfc"];

    internal static bool Check(string value, IReadOnlyList<string> modes, IReadOnlyDictionary<string, Func<string, bool>>? custom = null,
        Func<string, EmailDnsQuery, EmailDnsResponse>? dnsResolver = null)
    {
        int bytes;
        try { bytes = StrictUtf8.GetByteCount(value); }
        catch (EncoderFallbackException) { return false; }
        if (bytes > 254 || value.AsSpan().IndexOfAny('\r', '\n') >= 0) return false;
        foreach (var mode in modes.Count == 0 ? DefaultModes : modes)
        {
            bool valid;
            switch (mode)
            {
                case "filter": valid = Parse(value, filter: true, unicode: false, strict: false); break;
                case "filter_unicode": valid = Parse(value, filter: true, unicode: true, strict: false); break;
                case "strict": valid = Parse(value, filter: false, unicode: true, strict: true); break;
                case "rfc": valid = Parse(value, filter: false, unicode: true, strict: false); break;
                case "dns": valid = EmailDnsValidation.Passes(value, dnsResolver ?? throw new InvalidOperationException("Configure an email DNS resolver before using DNS validation.")); break;
                case "spoof": throw new NotSupportedException($"Email mode [{mode}] is not implemented yet.");
                default: valid = custom is not null && custom.TryGetValue(mode, out var callback) ? callback(value) : Parse(value, false, true, false); break;
            }
            if (!valid) return false;
        }
        return true;
    }

    private static bool Parse(string value, bool filter, bool unicode, bool strict)
    {
        if (!filter && value.EnumerateRunes().Any(rune => rune.IsAscii ? rune.Value < 32 && rune.Value is not (0 or 9 or 10 or 13) || rune.Value == 127 : !RfcUnicode(rune)))
            return false;
        var at = FindAt(value, filter);
        if (at <= 0 || at == value.Length - 1) return false;
        var local = value[..at]; var domain = value[(at + 1)..];
        var warning = Encoding.UTF8.GetByteCount(local) > 64;
        if (!Local(local, filter, unicode, ref warning, out var characters)) return false;
        if (filter && characters > 64) return false;
        if (!Domain(domain, filter, ref warning)) return false;
        return !strict || !warning;
    }

    private static int FindAt(string text, bool filter)
    {
        var at = -1; var quote = false; var comments = 0; var literal = false;
        for (var index = 0; index < text.Length; index++)
        {
            var c = text[index];
            if (literal) { if (c == ']') literal = false; continue; }
            if (c == '\\' && (quote || comments > 0))
            {
                if (!filter && quote && index + 1 < text.Length && text[index + 1] == '\\') continue;
                if (++index == text.Length) return -1;
                continue;
            }
            if (comments > 0) { if (c == '(') comments++; else if (c == ')') comments--; continue; }
            if (c == '"') { quote = !quote; continue; }
            if (quote) continue;
            if (c == '(') { comments++; continue; }
            if (at >= 0 && c == '[') { literal = true; continue; }
            if (c == '@' && !literal) { if (at >= 0) return -1; at = index; }
        }
        return quote || comments > 0 ? -1 : at;
    }

    private static bool Local(string local, bool filter, bool unicode, ref bool warning, out int characters)
    {
        characters = 0;
        var word = false; var afterDot = true; var quotedEnded = false;
        for (var index = 0; index < local.Length;)
        {
            var c = local[index];
            if (c is ' ' or '\t')
            {
                if (filter) return false;
                warning = true;
                while (index < local.Length && local[index] is ' ' or '\t') index++;
                if (index < local.Length && !afterDot && local[index] is not ('(' or '.')) return false;
                continue;
            }
            if (c == '(')
            {
                if (filter || !CommentTail(local, index)) return false;
                warning = true;
                return true;
            }
            if (c == '.')
            {
                if (afterDot) return false;
                afterDot = true; quotedEnded = false; index++; characters++; continue;
            }
            if (c == '"')
            {
                if (!afterDot) return false;
                warning = true; index++;
                var firstQuotedCharacter = true;
                var closed = false;
                while (index < local.Length)
                {
                    if (local[index] == '"') { index++; closed = true; break; }
                    if (local[index] == '\\')
                    {
                        if (++index >= local.Length) return false;
                        // Egulias treats a quote immediately after any backslash as escaped, including a run of backslashes.
                        if (!filter && local[index] == '\\') { characters++; firstQuotedCharacter = false; continue; }
                        var escaped = Rune.GetRuneAt(local, index);
                        if (filter && !escaped.IsAscii) return false;
                        index += escaped.Utf16SequenceLength; characters++; firstQuotedCharacter = false; continue;
                    }
                    var rune = Rune.GetRuneAt(local, index);
                    if (filter)
                    {
                        if (rune.IsAscii ? rune.Value is 0 or 9 or 10 or 13 or 32 : !unicode || !Rune.IsLetterOrDigit(rune) && !Rune.IsNumber(rune)) return false;
                    }
                    else if (rune.Value is 0 or 9 or 10 or 13 && !firstQuotedCharacter) return false;
                    index += rune.Utf16SequenceLength; characters++; firstQuotedCharacter = false;
                }
                if (!closed || !filter && index != local.Length) return false;
                word = true; afterDot = false; quotedEnded = true; continue;
            }
            if (quotedEnded) return false;
            if (!filter && c == '\\')
            {
                if (index + 1 < local.Length)
                {
                    var next = Rune.GetRuneAt(local, index + 1);
                    if (!next.IsAscii || Rune.IsLetterOrDigit(next)) return false;
                }
                word = true; afterDot = false; index++; characters++; continue;
            }
            var atom = Rune.GetRuneAt(local, index);
            if (!Atom(atom, filter, unicode)) return false;
            word = true; afterDot = false;
            index += atom.Utf16SequenceLength; characters++;
        }
        return word && !afterDot;
    }

    private static bool Atom(Rune rune, bool filter, bool unicode)
    {
        if (rune.IsAscii)
            return Rune.IsLetterOrDigit(rune) || "!#$%&'*+-/=?^_`{|}~".Contains((char)rune.Value) || !filter && rune.Value == 0;
        if (!unicode) return false;
        return filter ? Rune.IsLetter(rune) || Rune.IsNumber(rune) : RfcUnicode(rune);
    }

    private static bool RfcUnicode(Rune rune) => Rune.GetUnicodeCategory(rune) is not
        (UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol or
        UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned);

    private static bool Domain(string domain, bool filter, ref bool warning)
    {
        if (domain.StartsWith('[')) return Literal(domain, filter, ref warning);
        var normalized = new StringBuilder();
        for (var index = 0; index < domain.Length;)
        {
            if (domain[index] == '(')
            {
                if (filter || !Comment(domain, ref index) || index == domain.Length || domain.AsSpan(index).IndexOfAny('.', '[') < 0) return false;
                warning = true; continue;
            }
            normalized.Append(domain[index++]);
        }
        domain = normalized.ToString();
        if (domain.Length == 0 || Encoding.UTF8.GetByteCount(domain) > 253) return false;
        if (domain[0] == '[') return Literal(domain, filter, ref warning);
        var labels = domain.Split('.');
        if (labels.Length == 1) warning = true;
        if (filter && labels.Length < 2) return false;
        foreach (var label in labels)
        {
            if (label.Length == 0 || label[0] == '-' || label[^1] == '-' || Encoding.UTF8.GetByteCount(label) > 63) return false;
            foreach (var rune in label.EnumerateRunes())
                if (rune.IsAscii ? !Rune.IsLetterOrDigit(rune) && rune.Value != '-' : filter || !RfcUnicode(rune)) return false;
        }
        return !filter || char.IsAsciiLetter(labels[^1][0]);
    }

    private static bool Literal(string domain, bool filter, ref bool warning)
    {
        if (domain.Length < 2 || domain[^1] != ']') return false;
        warning = true;
        var literal = domain[1..^1];
        if (!filter) return literal.AsSpan().IndexOfAny("[]\\\0\r\n") < 0;
        if (literal.StartsWith("IPv6:", StringComparison.OrdinalIgnoreCase))
        {
            literal = literal[5..];
            return !literal.AsSpan().ContainsAnyExcept("0123456789abcdefABCDEF:.") &&
                IPAddress.TryParse(literal, out var ipv6) && ipv6.AddressFamily == AddressFamily.InterNetworkV6;
        }
        return IPAddress.TryParse(literal, out var ipv4) && ipv4.AddressFamily == AddressFamily.InterNetwork && ipv4.ToString() == literal;
    }

    // The pinned local-comment strategy consumes the remaining local part up to @.
    private static bool CommentTail(string text, int start)
    {
        var depth = 0;
        for (var index = start; index < text.Length; index++)
        {
            if (text[index] == '@') return false;
            if (text[index] == '(') depth++;
            else if (text[index] == ')' && --depth < 0) return false;
        }
        return depth == 0 && !".,[]<>:;".Contains(text[^1]);
    }

    private static bool Comment(string text, ref int index)
    {
        var depth = 0;
        for (; index < text.Length; index++)
        {
            var c = text[index];
            if (c == '\\') { if (++index == text.Length) return false; continue; }
            if (c == '(') depth++;
            else if (c == ')' && --depth == 0) { index++; return true; }
        }
        return false;
    }
}
