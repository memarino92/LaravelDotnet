using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace LaravelDotnet.Http;

public static class RequestPathExtensions
{
    public static string LaravelPath(this HttpRequest request)
    {
        var path = EncodedPath(request).Trim('/');
        return path.Length == 0 ? "/" : path;
    }

    public static string DecodedPath(this HttpRequest request) => Uri.UnescapeDataString(request.LaravelPath());

    public static string[] Segments(this HttpRequest request) =>
        request.DecodedPath().Split('/', StringSplitOptions.RemoveEmptyEntries);

    public static string? Segment(this HttpRequest request, int index, string? fallback = null)
    {
        if (index < 1) return fallback;
        var segments = request.Segments();
        return index > segments.Length ? fallback : segments[index - 1];
    }

    public static bool PathIs(this HttpRequest request, params string[] patterns) =>
        Str.IsAny(patterns, request.DecodedPath());

    internal static string EncodedPath(HttpRequest request)
    {
        // PathString can no longer distinguish an escaped percent from a literal percent.
        // Prefer the original target when it still describes the current (possibly mounted) request.
        var target = request.HttpContext.Features.Get<IHttpRequestFeature>()?.RawTarget;
        if (target is not { Length: > 0 } || target[0] != '/') return request.Path.ToUriComponent();
        var query = target.IndexOf('?');
        var path = query < 0 ? target : target[..query];
        if (!string.Equals(PathString.FromUriComponent(path).Value, (request.PathBase + request.Path).Value, StringComparison.Ordinal))
            return request.Path.ToUriComponent();
        if (!request.PathBase.HasValue) return path;
        var segments = request.PathBase.Value.Count(c => c == '/');
        var end = 0;
        for (var i = 0; i < segments; i++)
        {
            end = path.IndexOf('/', end + 1);
            if (end < 0) return "";
        }
        return path[end..];
    }
}
