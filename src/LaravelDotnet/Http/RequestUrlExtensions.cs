using System.Globalization;
using System.Net;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Http;

public static class RequestUrlExtensions
{
    public static string LaravelHost(this HttpRequest request) =>
        new HostString(request.Host.Host).ToUriComponent().ToLowerInvariant();

    public static string HttpHost(this HttpRequest request)
    {
        var host = request.Host;
        if (host.Port == (request.IsHttps ? 443 : 80)) host = new HostString(host.Host);
        return host.ToUriComponent().ToLowerInvariant();
    }

    public static string SchemeAndHttpHost(this HttpRequest request) => request.Scheme + "://" + request.HttpHost();

    public static string Root(this HttpRequest request) =>
        request.SchemeAndHttpHost() + request.PathBase.ToUriComponent().TrimEnd('/');

    public static string LaravelUrl(this HttpRequest request)
    {
        var path = request.PathBase.ToUriComponent() + RequestPathExtensions.EncodedPath(request);
        return request.SchemeAndHttpHost() + path.TrimEnd('/');
    }

    public static UriValue Uri(this HttpRequest request) => UriValue.Of(request.FullUrl());

    public static string FullUrl(this HttpRequest request)
    {
        var query = RequestQueryNormalizer.Normalize(request.QueryString.HasValue ? request.QueryString.Value[1..] : "");
        var url = request.LaravelUrl();
        return query.Length == 0 ? url : url + (!request.PathBase.HasValue && request.Path.Value is null or "" or "/" ? "/?" : "?") + query;
    }

    public static bool FullUrlIs(this HttpRequest request, params string[] patterns) => Str.IsAny(patterns, request.FullUrl());

    public static string FullUrlWithQuery(this HttpRequest request, IReadOnlyDictionary<string, object?> changes)
    {
        var current = RequestQueryNormalizer.ParseInput(request.QueryString.HasValue ? request.QueryString.Value[1..] : "");
        var merged = new PhpValueArray();
        foreach (var (key, value) in current.Concat(UriQueryCodec.Array(changes)))
            if (key is long) merged.Append(value); else merged[key] = value;
        return WithRawQuery(request, merged, keepEmpty: true);
    }

    public static string FullUrlWithoutQuery(this HttpRequest request, params string[] keys)
    {
        var current = RequestQueryNormalizer.ParseInput(request.QueryString.HasValue ? request.QueryString.Value[1..] : "");
        foreach (var key in keys) UriQueryCodec.Forget(current, key);
        return WithRawQuery(request, current, keepEmpty: false);
    }

    private static string WithRawQuery(HttpRequest request, PhpValueArray values, bool keepEmpty)
    {
        var url = request.LaravelUrl();
        if (!keepEmpty && values.Count == 0) return url;
        return url + (!request.PathBase.HasValue && request.Path.Value is null or "" or "/" ? "/?" : "?") + UriValue.EncodeQuery(values);
    }

    private static bool IsNumericKey(string key, out long number) =>
        long.TryParse(key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number) &&
        number.ToString(CultureInfo.InvariantCulture) == key;

    internal static readonly IComparer<string> QueryKeyOrder = Comparer<string>.Create(Arr.CompareKeys);

    private sealed class QueryMap : Dictionary<string, object?>
    {
        private long? nextIndex;
        public string? Key(string segment)
        {
            if (segment.Length == 0)
            {
                if (nextIndex == long.MaxValue && ContainsKey(nextIndex.Value.ToString(CultureInfo.InvariantCulture))) return null;
                segment = (nextIndex ?? 0).ToString(CultureInfo.InvariantCulture);
            }
            if (IsNumericKey(segment, out var index) && (nextIndex is null || index >= nextIndex))
                nextIndex = index == long.MaxValue ? index : index + 1;
            return segment;
        }
    }

    internal static Dictionary<string, object?> ParseQuery(HttpRequest request, bool preserveDots)
    {
        var query = request.QueryString.HasValue ? request.QueryString.Value[1..] : "";
        return ParseFields(query.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair =>
        {
            var separator = pair.IndexOf('=');
            return KeyValuePair.Create(WebUtility.UrlDecode(separator < 0 ? pair : pair[..separator]),
                separator < 0 ? "" : WebUtility.UrlDecode(pair[(separator + 1)..]));
        }), preserveDots);
    }

    internal static Dictionary<string, object?> ParseFields<T>(IEnumerable<KeyValuePair<string, T>> fields, bool preserveDots)
    {
        var root = new QueryMap();
        foreach (var (field, value) in fields)
        {
            var key = field.Split('\0')[0].TrimStart(' ');
            var bracket = key.IndexOf('[');
            if (bracket > 0 && key.IndexOf(']', bracket) < 0)
            { key = key.Replace('[', '_'); bracket = -1; }
            var name = bracket < 0 ? key : key[..bracket];
            if (name.Length == 0) continue;
            if (!preserveDots) name = name.Replace('.', '_').Replace(' ', '_');
            var parts = new List<string> { name };
            while (bracket >= 0 && bracket < key.Length && key[bracket] == '[' && parts.Count <= 65)
            {
                var close = key.IndexOf(']', bracket + 1);
                if (close < 0) break;
                var inside = key[(bracket + 1)..close];
                parts.Add(inside.Length == 1 && inside[0] is ' ' or '\t' or '\n' or '\r' or '\v' or '\f' ? "" : inside);
                bracket = close + 1;
            }
            // PHP's default max_input_nesting_level allows 64 bracket levels below the root.
            if (parts.Count > 65) continue;
            var map = root;
            for (var i = 0; i < parts.Count; i++)
            {
                var part = map.Key(parts[i]);
                if (part is null) break;
                if (i == parts.Count - 1)
                    map[part] = value;
                else
                {
                    if (map.GetValueOrDefault(part) is not QueryMap next) map[part] = next = new();
                    map = next;
                }
            }
        }
        return root;
    }
}
