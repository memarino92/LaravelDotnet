using LaravelDotnet.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LaravelDotnet.Routing;

public static class RouteNameExtensions
{
    /// <summary>Prepends a literal prefix to named endpoints in this route group.</summary>
    public static RouteGroupBuilder WithNamePrefix(this RouteGroupBuilder group, string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ((IEndpointConventionBuilder)group).Finally(endpoint =>
        {
            // Group final conventions run from the innermost group outward.
            var name = endpoint.Metadata.OfType<IEndpointNameMetadata>().LastOrDefault()?.EndpointName;
            if (name is null) return;
            SetName(endpoint, prefix + name);
        });
        return group;
    }

    /// <summary>Adds a name segment to the previously assigned route name.</summary>
    public static RouteHandlerBuilder AppendName(this RouteHandlerBuilder route, string suffix)
    {
        ArgumentNullException.ThrowIfNull(suffix);
        route.Add(endpoint =>
        {
            var name = endpoint.Metadata.OfType<IEndpointNameMetadata>().LastOrDefault()?.EndpointName + suffix;
            SetName(endpoint, name);
        });
        return route;
    }

    public static string? CurrentRouteName(this HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName;

    public static bool RouteIs(this HttpContext context, params string[] patterns) =>
        context.CurrentRouteName() is { } name && Str.IsAny(patterns, name);

    internal static void SetName(EndpointBuilder endpoint, string name)
    {
        endpoint.Metadata.Add(new EndpointNameMetadata(name));
        endpoint.Metadata.Add(new RouteNameMetadata(name));
    }
}
