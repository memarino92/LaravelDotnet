using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Html;
using LaravelDotnet.Validation;

namespace LaravelDotnet.Support;

// Laravel Uri and League URI component conventions. See LICENSE.laravel.md and LICENSE.uri.md.
[JsonConverter(typeof(UriValueJsonConverter))]
public partial class UriValue : IHtmlable, IHtmlContent, IJsonSerializable
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private sealed record SchemeInfo(long? Port, string Type, bool Special);
    private static readonly Dictionary<string, SchemeInfo> Schemes = LoadSchemes();
    private static Dictionary<string, SchemeInfo> LoadSchemes()
    {
        using var source = typeof(UriValue).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UriSchemes")!;
        return JsonSerializer.Deserialize<Dictionary<string, SchemeInfo>>(source, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }
    private readonly record struct Parts(string? Scheme, string? User, string? Password, string? Host, long? Port, string Path, string? Query, string? Fragment);
    private readonly Parts parts;
    private UriValue(Parts parts) => this.parts = parts;
    public UriValue(UriValue source) { ArgumentNullException.ThrowIfNull(source); parts = source.parts; }
    public UriValue(string uri = "") : this(Utf8.GetBytes(uri).AsSpan()) { }
    public UriValue(ReadOnlySpan<byte> uri)
    {
        foreach (var value in uri) if (value < 32 || value == 127) throw Invalid();
        if (!uri.IsEmpty && (uri[0] == 32 || uri[^1] == 32)) throw Invalid();
        var text = Encoding.Latin1.GetString(uri).Replace(" ", "%20", StringComparison.Ordinal);
        text = Regex.Replace(text, @"^((?:https?|wss?|ftp):)([/\\]+)([^/\\?#]*)(\\?)", match => match.Groups[1].Value + (match.Groups[2].Value.Contains('\\') ? "//" : match.Groups[2].Value) + match.Groups[3].Value + (match.Groups[4].Length > 0 ? "/" : ""), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var parsed = Regex.Match(text, @"^(?:(?<scheme>[A-Za-z][A-Za-z0-9+.-]*):)?(?://(?<authority>[^/?#]*))?(?<path>[^?#]*)(?:\?(?<query>[^#]*))?(?:#(?<fragment>.*))?$", RegexOptions.CultureInvariant);
        if (!parsed.Success) throw Invalid();
        string? Field(string name) => parsed.Groups[name].Success ? parsed.Groups[name].Value : null;
        string? user = null, password = null, host = null; long? port = null;
        var authority = Field("authority");
        if (authority is not null)
        {
            var at = authority.IndexOf('@');
            if (at >= 0)
            {
                var info = authority[..at]; authority = authority[(at + 1)..]; var colon = info.IndexOf(':');
                user = colon < 0 ? info : info[..colon]; password = colon < 0 ? null : info[(colon + 1)..];
            }
            if (authority.StartsWith('['))
            {
                var end = authority.IndexOf(']'); if (end < 0) throw Invalid();
                host = authority[..(end + 1)];
                if (authority.Length > end + 1) { if (authority[end + 1] != ':') throw Invalid(); port = ParsePort(authority[(end + 2)..]); }
            }
            else
            {
                var colon = authority.LastIndexOf(':'); host = colon < 0 ? authority : authority[..colon];
                if (colon >= 0) port = ParsePort(authority[(colon + 1)..]);
            }
        }
        parts = Normalize(new(Field("scheme"), user, password, host, port, Field("path")!, Field("query"), Field("fragment")));
    }
    public static UriValue Of(string uri = "") => new(uri);
    public static UriValue Of(UriValue uri) => new(uri);
    private static UriFormatException Invalid() => new("The URI or one of its components is invalid.");
    private static long? ParsePort(string text) => text.Length == 0 ? null : text.All(char.IsAsciiDigit) && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) ? port : throw Invalid();
    private static bool Unreserved(byte value) => value is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9' or (byte)'_' or (byte)'-' or (byte)'.' or (byte)'~';
    private static bool Hex(char value) => value is >= '0' and <= '9' or >= 'A' and <= 'F' or >= 'a' and <= 'f';
    private static string Encode(string raw, string extra)
    {
        var result = new StringBuilder();
        for (var index = 0; index < raw.Length; index++)
        {
            var value = (byte)raw[index];
            if (value == '%' && index + 2 < raw.Length && Hex(raw[index + 1]) && Hex(raw[index + 2])) { result.Append(raw.AsSpan(index, 3)); index += 2; }
            else if (Unreserved(value) || "!$&'()*+,;=".Contains((char)value) || extra.Contains((char)value)) result.Append((char)value);
            else result.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
        }
        return result.ToString();
    }
    private static string? HostName(string? raw)
    {
        if (raw is null || raw.Length == 0) return raw;
        if (raw.StartsWith('['))
        {
            var address = raw[1..^1]; var zone = address.IndexOf('%'); var ip = zone < 0 ? address : address[..zone];
            var future = Regex.Match(address, @"^v(?<version>[a-f0-9])+\.[a-z0-9_~.!$&'()*+,;=:-]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (future.Success && future.Groups["version"].Value is not ("4" or "6")) return raw;
            if (!IPAddress.TryParse(ip, out var parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6) throw Invalid();
            return raw;
        }
        if (raw.Any(value => value is ':' or '/' or '?' or '#' or '[' or ']' or '@' or ' ' or '\\')) throw Invalid();
        if (raw.Any(value => value > 127))
        {
            try { return new IdnMapping().GetAscii(Utf8.GetString(Encoding.Latin1.GetBytes(raw))).ToLowerInvariant(); }
            catch (ArgumentException) { throw Invalid(); }
        }
        var lowered = Regex.Replace(raw.ToLowerInvariant(), @"%([a-f0-9]{2})", match =>
        {
            var value = byte.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Unreserved(value) ? ((char)value).ToString().ToLowerInvariant() : "%" + match.Groups[1].Value.ToUpperInvariant();
        }, RegexOptions.CultureInvariant);
        for (var index = 0; index < lowered.Length; index++) if (lowered[index] == '%' && (index + 2 >= lowered.Length || !Hex(lowered[index + 1]) || !Hex(lowered[index + 2]))) throw Invalid();
        if (lowered.Any(value => !Unreserved((byte)value) && !"!$&'()*+,;=%".Contains(value))) throw Invalid();
        return lowered;
    }
    private static Parts Normalize(Parts value)
    {
        var scheme = value.Scheme?.ToLowerInvariant();
        if (scheme is not null && !Regex.IsMatch(scheme, @"^[a-z][a-z0-9+.-]*$", RegexOptions.CultureInvariant)) throw Invalid();
        var host = HostName(value.Host); var port = value.Port;
        if (port < 0) throw Invalid();
        if (scheme is not null && Schemes.TryGetValue(scheme, out var info) && info.Port == port) port = null;
        var user = value.User is null ? null : Encode(value.User, ""); var password = value.Password is null ? null : Encode(value.Password, ":");
        if (host is null && (user is not null || password is not null || port is not null)) throw Invalid();
        var path = Encode(value.Path, ":@/");
        if (host is not null && path.Length > 0 && !path.StartsWith('/')) path = "/" + path;
        if (host is null && path.StartsWith("//", StringComparison.Ordinal)) path = "/." + path;
        if (scheme is null && host is null && path.Split('/')[0].Contains(':')) throw Invalid();
        var query = value.Query is null ? null : Encode(value.Query, ":@/?"); var fragment = value.Fragment is null ? null : Encode(value.Fragment, ":@/?");
        if (scheme == "data")
        {
            if (value.Path.Any(character => character > 127)) throw Invalid();
            if (path.Length == 0) path = "text/plain;charset=us-ascii,";
            var comma = path.IndexOf(','); if (comma < 0) throw Invalid();
            var meta = path[..comma]; var semicolon = meta.IndexOf(';');
            var mime = semicolon < 0 ? meta : meta[..semicolon]; var parameters = semicolon < 0 ? "charset=us-ascii" : meta[(semicolon + 1)..];
            if (mime.Length == 0) mime = "text/plain";
            if (parameters.Length == 0) parameters = "charset=us-ascii";
            if (!Regex.IsMatch(mime, @"^[a-zA-Z0-9_]+/[-.a-zA-Z0-9_]+(?:\+[-.a-zA-Z0-9_]+)?$", RegexOptions.CultureInvariant)) throw Invalid();
            var binary = Regex.Match(parameters, @"(?:;|^)base64$", RegexOptions.CultureInvariant);
            var parameterValues = binary.Success ? parameters[..binary.Index] : parameters;
            if (parameterValues.Split(';').Any(parameter => parameter.Length > 0 && (parameter.Count(character => character == '=') != 1 || parameter.Split('=')[0].Equals("base64", StringComparison.OrdinalIgnoreCase)))) throw Invalid();
            var data = path[(comma + 1)..];
            if (binary.Success && (Str.FromBase64(data, true) is not { } decoded || Convert.ToBase64String(decoded) != data)) throw Invalid();
            path = (mime.Length == 0 ? "text/plain" : mime) + ";" + parameters + path[comma..];
        }
        if (scheme == "file") path = Regex.Replace(path, @"^(/)?([a-zA-Z])(?::|\||%7C)(.*)", match => match.Groups[1].Value + match.Groups[2].Value + ":" + match.Groups[3].Value, RegexOptions.CultureInvariant);
        var result = new Parts(scheme, user, password, host, port, path, query, fragment);
        if (scheme is not null && Schemes.TryGetValue(scheme, out var known))
        {
            var noAuthority = host is null && user is null && password is null && port is null;
            var nonemptyHost = !string.IsNullOrEmpty(host);
            var valid = scheme switch
            {
                "blob" => noAuthority && query is null && fragment is null && ValidBlob(path),
                "mailto" => noAuthority && fragment is null && ValidMailto(path, query),
                "data" or "about" or "javascript" => noAuthority && query is null && fragment is null,
                "file" => host is not null && user is null && password is null && port is null && query is null && fragment is null,
                "ftp" or "gopher" or "afp" or "dict" or "msrps" or "msrp" or "mtqp" or "rsync" or "ssh" or "svn" or "snmp" => nonemptyHost && query is null && fragment is null,
                "https" or "http" => nonemptyHost,
                "ws" or "wss" or "ipp" or "ipps" => nonemptyHost && fragment is null,
                "ldap" or "ldaps" or "acap" or "imaps" or "imap" or "redis" => fragment is null,
                "prospero" => fragment is null && query is null && user is null && password is null,
                "urn" => ValidUrn(result),
                "telnet" or "tn3270" => fragment is null && query is null && path is "" or "/",
                "vnc" => host is not null && fragment is null && path.Length == 0,
                _ => known.Type == "Unknown" || known.Type == "Opaque" && host is null || known.Type == "Hierarchical" && host is not null,
            };
            if (!valid) throw Invalid();
        }
        return result;
    }
    private static bool ValidUrn(Parts value)
    {
        var parsed = Regex.Match(Build(value), @"^urn:(?<nid>[a-z0-9][a-z0-9-]{0,30}[a-z0-9]):(?<nss>.*?)(?:\?\+(?<r>.*?))?(?:\?=(?<q>.*?))?(?:#(?<f>.*))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!parsed.Success || parsed.Groups["nss"].Length == 0 || Encode(parsed.Groups["nss"].Value, ":@/") != parsed.Groups["nss"].Value) return false;
        return new[] { "r", "q", "f" }.All(name => !parsed.Groups[name].Success || parsed.Groups[name].Length > 0 && parsed.Groups[name].Value.IndexOfAny(['?', '#']) < 0);
    }
    private static bool ValidBlob(string path)
    {
        var slash = path.LastIndexOf('/');
        if (slash < 1 || !Regex.IsMatch(path[(slash + 1)..], @"^[a-f0-9]{8}-[a-f0-9]{4}-[1-5][a-f0-9]{3}-[89ab][a-f0-9]{3}-[a-f0-9]{12}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return false;
        if (path[..slash] == "null") return true;
        try { var uri = new UriValue(path[..slash]); return uri.RawPath.Length == 0 && uri.RawQuery is null && uri.Fragment() is null && uri.Scheme() is { } scheme && Schemes.TryGetValue(scheme, out var known) && known.Special; }
        catch (UriFormatException) { return false; }
    }
    private static string PercentDecode(string value)
    {
        var bytes = new List<byte>();
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '%' && index + 2 < value.Length && Hex(value[index + 1]) && Hex(value[index + 2])) { bytes.Add(byte.Parse(value.AsSpan(index + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); index += 2; }
            else bytes.Add((byte)value[index]);
        }
        return Utf8.GetString(bytes.ToArray());
    }
    private static bool ValidMailto(string path, string? query)
    {
        if (query?.Contains('?') == true) return false;
        bool Emails(string value) => value.Length > 0 && value.Split(',').All(email => EmailSyntax.Check(PercentDecode(email), ["filter"]));
        var to = false;
        try
        {
            foreach (var pair in (query ?? "").Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var equals = pair.IndexOf('='); var name = equals < 0 ? pair : pair[..equals]; var content = equals < 0 ? null : pair[(equals + 1)..];
                if (name.ToLowerInvariant() is "to" or "cc" or "bcc" or "reply-to" or "from" or "sender" or "resent-to" or "resent-cc" or "resent-bcc" or "resent-from" or "resent-sender" or "return-path" or "delivery-to" or "site-owner")
                {
                    if (content is null || !Emails(content)) return false;
                    to |= name.Equals("to", StringComparison.OrdinalIgnoreCase);
                }
                else if (!Regex.IsMatch(PercentDecode(name), @"^[a-zA-Z0-9'`#$%&*+.^_|~!-]+$", RegexOptions.CultureInvariant)) return false;
            }
            return path.Length == 0 ? to : Emails(path);
        }
        catch (DecoderFallbackException) { return false; }
    }
    private static string Build(Parts value)
    {
        var authority = value.Host is null ? "" : "//" + (value.User is null && value.Password is null ? "" : value.User + (value.Password is null ? "" : ":" + value.Password) + "@") + value.Host + (value.Port is null ? "" : ":" + value.Port.Value.ToString(CultureInfo.InvariantCulture));
        return (value.Scheme is null ? "" : value.Scheme + ":") + authority + value.Path + (value.Query is null ? "" : "?" + value.Query) + (value.Fragment is null ? "" : "#" + value.Fragment);
    }
    protected virtual UriValue New(UriValue value) => value;
    private UriValue Change(Parts value) => New(new UriValue(Normalize(value)));
    private static string Raw(string value) => Encoding.Latin1.GetString(Utf8.GetBytes(value));
    public string? Authority() => parts.Host is null ? null : (parts.User is null && parts.Password is null ? "" : User(true) + "@") + parts.Host + (parts.Port is null ? "" : ":" + parts.Port.Value.ToString(CultureInfo.InvariantCulture));
    public string? Scheme() => parts.Scheme;
    public string? User(bool withPassword = false) => withPassword && parts.Password is not null ? parts.User + ":" + parts.Password : parts.User;
    public string? Password() => parts.Password;
    public string? Host() => parts.Host;
    public long? Port() => parts.Port;
    public string? Origin()
    {
        if (parts.Scheme == "blob")
        {
            var slash = parts.Path.LastIndexOf('/'); if (slash < 1 || parts.Path[..slash] == "null") return null;
            try { return new UriValue(parts.Path[..slash]).Origin(); } catch (UriFormatException) { return null; }
        }
        if (parts.Scheme is null || !Schemes.TryGetValue(parts.Scheme, out var scheme) || !scheme.Special || string.IsNullOrEmpty(parts.Host)) return null;
        var host = parts.Host;
        var ip = host.Trim('[', ']'); var zone = ip.IndexOf('%'); var suffix = zone < 0 ? "" : ip[zone..];
        if (IPAddress.TryParse(zone < 0 ? ip : ip[..zone], out var address)) host = address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? "[" + address + suffix + "]" : address.ToString();
        return parts.Scheme + "://" + host + (parts.Port is null ? "" : ":" + parts.Port.Value.ToString(CultureInfo.InvariantCulture));
    }
    public string Path() => parts.Path.Trim('/') is { Length: > 0 } path ? path : "/";
    public string RawPath => parts.Path;
    public string? RawQuery => parts.Query;
    public UriQueryString Query() => new(this);
    public Collection PathSegments() => new(Path() == "/" ? Array.Empty<string>() : Path().Split('/'));
    public string? Fragment() => parts.Fragment;
    public UriValue WithScheme(string scheme) => Change(parts with { Scheme = Raw(scheme) });
    public UriValue WithUser(string? user, string? password = null) => Change(parts with { User = user is null ? null : Raw(user), Password = password is null ? null : Raw(password) });
    public UriValue WithUser(ReadOnlySpan<byte> user) => Change(parts with { User = Encoding.Latin1.GetString(user), Password = null });
    public UriValue WithUser(ReadOnlySpan<byte> user, ReadOnlySpan<byte> password) => Change(parts with { User = Encoding.Latin1.GetString(user), Password = Encoding.Latin1.GetString(password) });
    public UriValue WithHost(string host) => Change(parts with { Host = Raw(host) });
    public UriValue WithHost(ReadOnlySpan<byte> host) => Change(parts with { Host = Encoding.Latin1.GetString(host) });
    public UriValue WithPort(long? port) => Change(parts with { Port = port });
    public UriValue WithPath(string path) => WithPath(Utf8.GetBytes(path).AsSpan());
    public UriValue WithPath(ReadOnlySpan<byte> path)
    {
        var raw = Encoding.Latin1.GetString(path); return Change(parts with { Path = "/" + raw.TrimStart('/') });
    }
    public UriValue WithFragment(string fragment) => Change(parts with { Fragment = Raw(fragment) });
    public UriValue WithFragment(ReadOnlySpan<byte> fragment) => Change(parts with { Fragment = Encoding.Latin1.GetString(fragment) });
    public UriValue WithoutFragment() => Change(parts with { Fragment = null });
    public string Value() => Build(parts);
    public override string ToString() => Value();
    public string ToHtml() => Value();
    public void WriteTo(TextWriter writer, HtmlEncoder encoder) { ArgumentNullException.ThrowIfNull(writer); writer.Write(Value()); }
    public Stringable ToStringable() => new(Value());
    public object JsonSerialize() => Value();
    public bool IsEmpty() => Value().Trim(' ', '\t', '\r', '\n', '\v', '\0').Length == 0;
    public bool IsNotEmpty() => !IsEmpty();
    public byte[] DecodeUtf8()
    {
        var value = Value(); if (parts.Query is null or "" || Query().ToArrayUtf8().Count == 0) return Utf8.GetBytes(value);
        var bytes = new List<byte>(); var query = parts.Query;
        for (var index = 0; index < query.Length; index++)
        {
            if (query[index] == '%' && index + 2 < query.Length && Hex(query[index + 1]) && Hex(query[index + 2])) { bytes.Add(byte.Parse(query.AsSpan(index + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); index += 2; }
            else bytes.Add((byte)query[index]);
        }
        var decoded = Encoding.Latin1.GetString(bytes.ToArray());
        return Encoding.Latin1.GetBytes(value.Replace(query, decoded, StringComparison.Ordinal));
    }
    public string Decode() => Utf8.GetString(DecodeUtf8());
}

public sealed class UriValueJsonConverter : JsonConverter<UriValue>
{
    public override bool CanConvert(Type typeToConvert) => typeof(UriValue).IsAssignableFrom(typeToConvert);
    public override UriValue? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (typeToConvert != typeof(UriValue)) throw new NotSupportedException("Derived URI values require their own JSON reader.");
        if (reader.TokenType != JsonTokenType.String) throw new JsonException("URI JSON must be a string.");
        return new(reader.GetString()!);
    }
    public override void Write(Utf8JsonWriter writer, UriValue value, JsonSerializerOptions options) => writer.WriteStringValue(value.Value());
}
