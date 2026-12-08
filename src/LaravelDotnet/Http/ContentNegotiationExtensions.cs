using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace LaravelDotnet.Http;

public static class ContentNegotiationExtensions
{
    private static readonly Dictionary<string, string[]> Formats = new(StringComparer.Ordinal)
    {
        ["html"] = ["text/html", "application/xhtml+xml"], ["txt"] = ["text/plain"],
        ["js"] = ["application/javascript", "application/x-javascript", "text/javascript"], ["css"] = ["text/css"],
        ["json"] = ["application/json", "application/x-json"], ["jsonld"] = ["application/ld+json"],
        ["xml"] = ["text/xml", "application/xml", "application/x-xml"], ["rdf"] = ["application/rdf+xml"],
        ["atom"] = ["application/atom+xml"], ["rss"] = ["application/rss+xml"],
        ["form"] = ["application/x-www-form-urlencoded", "multipart/form-data"], ["soap"] = ["application/soap+xml"],
        ["problem"] = ["application/problem+json"], ["hal"] = ["application/hal+json", "application/hal+xml"],
        ["jsonapi"] = ["application/vnd.api+json"], ["yaml"] = ["text/yaml", "application/x-yaml"],
        ["wbxml"] = ["application/vnd.wap.wbxml"], ["pdf"] = ["application/pdf"], ["csv"] = ["text/csv"]
    };

    public static bool IsJson(this HttpRequest request) => JsonType(request.ContentType);
    public static bool WantsJson(this HttpRequest request) => JsonType(Acceptable(request).FirstOrDefault());
    public static bool WantsMarkdown(this HttpRequest request) =>
        Acceptable(request).FirstOrDefault()?.StartsWith("text/markdown", StringComparison.OrdinalIgnoreCase) == true;

    public static bool AcceptsAnyContentType(this HttpRequest request) =>
        Acceptable(request).FirstOrDefault() is null or "*" or "*/*";

    public static bool AcceptsJson(this HttpRequest request) => request.Accepts("application/json");
    public static bool AcceptsHtml(this HttpRequest request) => request.Accepts("text/html");
    public static bool AcceptsMarkdown(this HttpRequest request) => request.Accepts("text/markdown");

    public static string Format(this HttpRequest request, string fallback = "html")
    {
        foreach (var accept in Acceptable(request))
            foreach (var (name, types) in Formats)
                if (types.Contains(accept, StringComparer.OrdinalIgnoreCase)) return name;
        return fallback;
    }

    public static bool ExpectsJson(this HttpRequest request)
    {
        var ajax = request.Headers["X-Requested-With"].FirstOrDefault() == "XMLHttpRequest";
        var pjax = request.Headers["X-PJAX"].FirstOrDefault() is not (null or "" or "0");
        return ajax && !pjax && request.AcceptsAnyContentType() || request.WantsJson();
    }

    public static bool Accepts(this HttpRequest request, params string[] contentTypes)
    {
        var accepts = Acceptable(request);
        return accepts.Length == 0 || accepts.Any(accept => accept is "*" or "*/*" || contentTypes.Any(type =>
            Matches(accept, type) || IncludesSubtype(accept, type)));
    }

    public static string? Prefers(this HttpRequest request, params string[] contentTypes)
    {
        foreach (var accept in Acceptable(request))
        {
            if (accept is "*" or "*/*") return contentTypes.FirstOrDefault();
            foreach (var option in contentTypes)
            {
                var type = Formats.TryGetValue(option, out var types) ? types[0] : option;
                if (Matches(type, accept) || IncludesSubtype(accept, type)) return option;
            }
        }
        return null;
    }

    private static bool JsonType(string? mediaType) => mediaType is not null &&
        (mediaType.Contains("/json", StringComparison.OrdinalIgnoreCase) || mediaType.Contains("+json", StringComparison.OrdinalIgnoreCase));

    private static bool Matches(string actual, string candidate)
    {
        if (actual.Equals(candidate, StringComparison.OrdinalIgnoreCase)) return true;
        var slash = actual.IndexOf('/');
        return slash > 0 && candidate.StartsWith(actual[..(slash + 1)], StringComparison.OrdinalIgnoreCase)
            && candidate.Length > actual.Length + 1 && candidate.EndsWith("+" + actual[(slash + 1)..], StringComparison.OrdinalIgnoreCase);
    }

    private static bool IncludesSubtype(string accept, string candidate)
    {
        var slash = candidate.IndexOf('/');
        return slash > 0 && accept.Equals(candidate[..slash] + "/*", StringComparison.OrdinalIgnoreCase);
    }

    private static string[] Acceptable(HttpRequest request) =>
        request.Headers.GetCommaSeparatedValues("Accept").Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(raw => MediaTypeHeaderValue.TryParse(raw, out var parsed)
                ? (Type: parsed.MediaType.Value!, Quality: parsed.Quality ?? 1)
                : (Type: raw.Trim(), Quality: 1d))
            .OrderByDescending(item => item.Quality).Select(item => item.Type).ToArray();
}
