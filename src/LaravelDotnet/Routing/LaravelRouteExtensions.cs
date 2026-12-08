using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LaravelDotnet.Routing;

public static class LaravelRouteExtensions
{
    public static RouteHandlerBuilder MapLaravelGet(
        this IEndpointRouteBuilder endpoints, string uri, Delegate handler)
    {
        var route = RouteUri.Parse(uri);
        return endpoints.MapMethods(route.Template, [HttpMethods.Get, HttpMethods.Head], handler)
            .WithMetadata(route);
    }
}
