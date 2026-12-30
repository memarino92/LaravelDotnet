using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Auth;

public static class GuestAuthorizationExtensions
{
    public static RouteHandlerBuilder WithGuest(this RouteHandlerBuilder route, params string[] schemes) =>
        route.WithGuest(DefaultRedirect, schemes);

    public static RouteHandlerBuilder WithGuest(this RouteHandlerBuilder route,
        Func<HttpContext, IResult> whenAuthenticated, params string[] schemes)
    {
        ArgumentNullException.ThrowIfNull(whenAuthenticated);
        var names = schemes.Length == 0 ? new string?[] { null } : schemes.Cast<string?>().ToArray();
        return route.AddEndpointFilter(async (invocation, next) =>
        {
            var context = invocation.HttpContext;
            var manager = context.RequestServices.GetRequiredService<AuthenticationManager>();
            foreach (var scheme in names)
                if (await manager.Guard(scheme).CheckAsync()) return whenAuthenticated(context);
            return await next(invocation);
        });
    }

    private static IResult DefaultRedirect(HttpContext context)
    {
        var links = context.RequestServices.GetRequiredService<LinkGenerator>();
        foreach (var name in new[] { "dashboard", "home" })
            if (links.GetPathByName(context, name, values: null) is { } path) return Results.Redirect(path);
        var endpoints = context.RequestServices.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();
        foreach (var name in new[] { "dashboard", "home" })
            if (endpoints.Any(endpoint => endpoint.RoutePattern.RawText?.Trim('/') == name
                && (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>() is not { } methods
                    || methods.HttpMethods.Count == 0 || methods.HttpMethods.Contains("GET", StringComparer.OrdinalIgnoreCase))))
                return Results.Redirect(context.Request.PathBase + "/" + name);
        return Results.Redirect(context.Request.PathBase + "/");
    }
}
