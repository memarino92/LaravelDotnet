using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Http;

public static class RequestHeaderExtensions
{
    public static Dictionary<string, string?[]> Header(this HttpRequest request) =>
        request.Headers.GroupBy(pair => HeaderName(pair.Key), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.SelectMany(pair => pair.Value).ToArray());

    public static string? Header(this HttpRequest request, string key, string? fallback = null)
    {
        var name = key.Replace('_', '-');
        foreach (var pair in request.Headers)
            if (pair.Key.Replace('_', '-').Equals(name, StringComparison.OrdinalIgnoreCase))
                return pair.Value.FirstOrDefault() ?? fallback;
        return fallback;
    }

    private static string HeaderName(string key) => key.Replace('_', '-').ToLowerInvariant();

    public static bool HasHeader(this HttpRequest request, string key) => request.Header(key) is not null;
    public static string? UserAgent(this HttpRequest request) => request.Header("User-Agent");

    public static Dictionary<string, string> Cookie(this HttpRequest request) =>
        request.Cookies.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    public static string? Cookie(this HttpRequest request, string key, string? fallback = null)
    {
        foreach (var pair in request.Cookies)
            if (pair.Key == key) return pair.Value;
        return fallback;
    }

    public static bool HasCookie(this HttpRequest request, string key) => request.Cookie(key) is not null;

    public static string? BearerToken(this HttpRequest request)
    {
        const string scheme = "Bearer ";
        var header = request.Headers.Authorization.FirstOrDefault();
        if (header is null) return null;
        var position = header.LastIndexOf(scheme, StringComparison.OrdinalIgnoreCase);
        if (position < 0) return null;
        var start = position + scheme.Length;
        var comma = header.IndexOf(',', start);
        return comma < 0 ? header[start..] : header[start..comma];
    }

    public static bool IsAjax(this HttpRequest request) =>
        request.Headers["X-Requested-With"].FirstOrDefault() == "XMLHttpRequest";

    public static bool IsPjax(this HttpRequest request) =>
        request.Headers["X-PJAX"].FirstOrDefault() is not (null or "" or "0");

    public static bool IsPrefetch(this HttpRequest request)
    {
        var purpose = request.Headers["Sec-Purpose"].FirstOrDefault().AsSpan();
        var separator = purpose.IndexOf(';');
        if (separator >= 0) purpose = purpose[..separator];
        return string.Equals(request.Headers["X-Moz"].FirstOrDefault(), "prefetch", StringComparison.OrdinalIgnoreCase)
            || string.Equals(request.Headers["Purpose"].FirstOrDefault(), "prefetch", StringComparison.OrdinalIgnoreCase)
            || purpose.Trim(" \t\n\r\0\v").Equals("prefetch", StringComparison.OrdinalIgnoreCase);
    }
}
