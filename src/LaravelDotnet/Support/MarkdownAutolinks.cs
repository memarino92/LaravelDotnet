using System.Text;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using PCRE;

namespace LaravelDotnet.Support;

// Adapts League CommonMark 2.13.1 EmailAutolinkParser and candidate handling.
// See LICENSE.commonmark.md; original modifications are MIT licensed.
internal static class MarkdownAutolinks
{
    private const string EmailPattern = @"/(?:\G(?<=[A-Za-z0-9\-_])(?:\.[A-Za-z0-9][A-Za-z0-9\-_]*+){1,64}+|(?<![A-Za-z0-9.\-_+])_++(?=(?!\.)[A-Za-z0-9.\-_+]++@[A-Za-z0-9\-_]*+(?:\.[A-Za-z0-9][A-Za-z0-9\-_]*+){1,64}+(?<=_)(?!@|\.[A-Za-z0-9]))|(?:(?<![A-Za-z0-9])(?:mailto|xmpp):|\G|(?<![A-Za-z0-9.\-_+]))[A-Za-z0-9.\-_+]++@[A-Za-z0-9\-_]*+(?:(?:\.[A-Za-z0-9][A-Za-z0-9\-_]*+){1,64}+(?:(?<=[A-Za-z])|(?!@))|(?!@|\.[A-Za-z0-9])))/";
    private static readonly PcreRegex8Bit Emails = PhpRegex.Compile(Encoding.ASCII.GetBytes(EmailPattern)) ?? throw new InvalidOperationException("Invalid email autolink expression.");
    private static bool Alphanumeric(byte value) => value is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9';
    private static bool Label(byte value) => Alphanumeric(value) || value is (byte)'-' or (byte)'_';
    internal static void ApplyEmails(MarkdownDocument document)
    {
        foreach (var literal in document.Descendants<LiteralInline>().ToArray())
        {
            var inLink = false;
            for (var ancestor = literal.Parent; ancestor is not null; ancestor = ancestor.Parent)
                if (ancestor is LinkInline) { inLink = true; break; }
            if (inLink) continue;
            var bytes = Encoding.UTF8.GetBytes(literal.Content.ToString());
            if (!bytes.Contains((byte)'@')) continue;
            using var buffer = Emails.CreateMatchBuffer(new PcreMatchSettings { MatchLimit = 1_000_000, DepthLimit = 100_000 });
            var search = literal.IsFirstCharacterEscaped ? 1 : 0; var written = 0; var changed = false;
            while (search < bytes.Length)
            {
                var match = buffer.Match(bytes, search);
                if (!match.Success) break;
                search = match.EndIndex;
                if (!match.Value.Contains((byte)'@')) continue;
                var at = match.Index + match.Value.IndexOf((byte)'@');
                if (!bytes.AsSpan(at, search - at).Contains((byte)'.')) continue;
                while (search + 1 < bytes.Length && bytes[search] == '.' && Alphanumeric(bytes[search + 1]))
                {
                    search += 2;
                    while (search < bytes.Length && Label(bytes[search])) search++;
                }
                var end = search;
                var address = Encoding.UTF8.GetString(bytes.AsSpan(match.Index, end - match.Index));
                var resourceEnd = end;
                if (address.StartsWith("xmpp:", StringComparison.Ordinal) && end < bytes.Length && bytes[end] == '/')
                {
                    resourceEnd++;
                    while (resourceEnd < bytes.Length && (Label(bytes[resourceEnd]) || bytes[resourceEnd] is (byte)'@' or (byte)'.')) resourceEnd++;
                    while (resourceEnd > end + 1 && bytes[resourceEnd - 1] is (byte)'.' or (byte)'-' or (byte)'_') resourceEnd--;
                }
                if (resourceEnd > end + 1) { end = resourceEnd; address = Encoding.UTF8.GetString(bytes.AsSpan(match.Index, end - match.Index)); }
                else if (bytes[end - 1] is not (>= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z')) continue;
                if (match.Index > written) literal.InsertBefore(new LiteralInline(Encoding.UTF8.GetString(bytes.AsSpan(written, match.Index - written))));
                var link = new LinkInline { Url = address.Contains(':') ? address : "mailto:" + address, IsAutoLink = true, IsClosed = true };
                link.AppendChild(new LiteralInline(address));
                literal.InsertBefore(link);
                written = search = end;
                changed = true;
            }
            if (!changed) continue;
            if (written < bytes.Length) literal.InsertBefore(new LiteralInline(Encoding.UTF8.GetString(bytes.AsSpan(written))));
            literal.Remove();
        }
    }
}
