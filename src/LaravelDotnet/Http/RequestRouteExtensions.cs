using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Http;

public static class RequestRouteExtensions
{
    public static object? RouteParameter(this HttpRequest request, string key, object? fallback = null) =>
        request.HttpContext.GetEndpoint() is null ? null : Arr.Get(request.RouteValues, key, fallback);
}
