using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using LaravelDotnet.Routing;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;

namespace LaravelDotnet.Http;

public static class RequestRouteExtensions
{
    public static object? RouteParameter(this HttpRequest request, string key, object? fallback = null) =>
        request.HttpContext.GetEndpoint() is null ? null : Arr.Get(request.RouteValues, key, fallback);
    public static string Fingerprint(this HttpRequest request)
    {
        if (request.HttpContext.GetEndpoint() is not RouteEndpoint endpoint)
            throw new InvalidOperationException("Unable to generate fingerprint. Route unavailable.");
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
        var template = RouteUri.Parse(endpoint.RoutePattern.RawText ?? endpoint.Metadata.GetMetadata<RouteUri>()?.Template ?? "/").Template.Trim('/');
        if (template.Length == 0) template = "/";
        var hosts = endpoint.Metadata.GetMetadata<IHostMetadata>()?.Hosts;
        var domain = hosts is { Count: > 0 } ? hosts.Count == 1 ? hosts[0] : hosts.FirstOrDefault(MatchesHost) ?? hosts[0] : null;
        var value = string.Join("|", methods.Concat([domain, template, request.HttpContext.Connection.RemoteIpAddress?.ToString()]));
        return Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(value)));

        bool MatchesHost(string pattern)
        {
            var colon = pattern.LastIndexOf(':'); var port = pattern.LastIndexOf(']') < colon ? pattern[(colon + 1)..] : "";
            if (colon >= 0 && (port == "*" || int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                if (port != "*" && int.Parse(port, CultureInfo.InvariantCulture) != (request.Host.Port ?? (request.IsHttps ? 443 : 80))) return false;
                pattern = pattern[..colon];
            }
            return HostString.MatchesAny(new StringSegment(request.Host.Value), [new StringSegment(pattern)]);
        }
    }

}
