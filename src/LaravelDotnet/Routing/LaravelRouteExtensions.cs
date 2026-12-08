using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LaravelDotnet.Routing;

public static class LaravelRouteExtensions
{
    private sealed record MissingModelHandler(Func<HttpContext, IResult> Respond);

    public static RouteHandlerBuilder WhenModelMissing(this RouteHandlerBuilder route, Func<HttpContext, IResult> respond)
    {
        ArgumentNullException.ThrowIfNull(respond);
        return route.WithMetadata(new MissingModelHandler(respond));
    }

    public static RouteHandlerBuilder MapLaravelGet(this IEndpointRouteBuilder endpoints, string uri, Delegate handler)
        => endpoints.MapLaravelMatch(uri, [HttpMethods.Get], handler);

    /// <summary>Handles otherwise unmatched GET and HEAD paths within the current route group.</summary>
    public static RouteHandlerBuilder MapLaravelFallback(this IEndpointRouteBuilder endpoints, Delegate handler)
        => endpoints.MapLaravelGet("/{**fallbackPlaceholder}", handler).WithOrder(int.MaxValue);

    public static RouteHandlerBuilder MapLaravelPost(this IEndpointRouteBuilder endpoints, string uri, Delegate handler)
        => endpoints.MapLaravelMatch(uri, [HttpMethods.Post], handler);

    public static RouteHandlerBuilder MapLaravelPut(this IEndpointRouteBuilder endpoints, string uri, Delegate handler)
        => endpoints.MapLaravelMatch(uri, [HttpMethods.Put], handler);

    public static RouteHandlerBuilder MapLaravelPatch(this IEndpointRouteBuilder endpoints, string uri, Delegate handler)
        => endpoints.MapLaravelMatch(uri, [HttpMethods.Patch], handler);

    public static RouteHandlerBuilder MapLaravelDelete(this IEndpointRouteBuilder endpoints, string uri, Delegate handler)
        => endpoints.MapLaravelMatch(uri, [HttpMethods.Delete], handler);

    public static RouteHandlerBuilder MapLaravelOptions(this IEndpointRouteBuilder endpoints, string uri, Delegate handler)
        => endpoints.MapLaravelMatch(uri, [HttpMethods.Options], handler);

    public static RouteHandlerBuilder MapLaravelQuery(this IEndpointRouteBuilder endpoints, string uri, Delegate handler)
        => endpoints.MapLaravelMatch(uri, ["QUERY"], handler);

    public static RouteHandlerBuilder MapLaravelAny(this IEndpointRouteBuilder endpoints, string uri, Delegate handler)
        => endpoints.MapLaravelMatch(uri, ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS", "QUERY"], handler);

    public static RouteHandlerBuilder MapLaravelMatch(this IEndpointRouteBuilder endpoints, string uri,
        IEnumerable<string> methods, Delegate handler)
    {
        ArgumentNullException.ThrowIfNull(methods);
        var verbs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var method in methods)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(method);
            verbs.Add(method.ToUpperInvariant());
        }
        if (verbs.Count == 0)
            throw new ArgumentException("Specify at least one HTTP method.", nameof(methods));
        if (verbs.Contains(HttpMethods.Get))
            verbs.Add(HttpMethods.Head);

        var route = RouteUri.Parse(uri);
        return endpoints.MapMethods(route.Template, verbs, handler)
            .WithMetadata(route)
            .AddEndpointFilterFactory((context, next) =>
            {
                if (!context.MethodInfo.GetParameters().Any(p => typeof(IRouteModelArgument).IsAssignableFrom(p.ParameterType)))
                    return next;

                return invocation =>
                {
                    if (!invocation.Arguments.Any(arg => arg is IRouteModelArgument { IsMissing: true }))
                        return next(invocation);

                    var http = invocation.HttpContext;
                    var missing = http.GetEndpoint()?.Metadata.GetMetadata<MissingModelHandler>();
                    return ValueTask.FromResult<object?>(missing?.Respond(http) ?? Results.NotFound());
                };
            });
    }
}
