using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Routing;

public static class NamedRouteExtensions
{
    /// <summary>Generates a URL for an endpoint registered with WithName.</summary>
    public static string RouteUrl(this HttpContext context, string name, object? parameters = null, bool absolute = true)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(name);

        var values = new RouteValueDictionary(parameters);
        var links = context.RequestServices.GetRequiredService<LinkGenerator>();
        var request = context.Request;
        // Use the explicit-address overloads so the current request's route values cannot fill missing parameters.
        var url = absolute
            ? links.GetUriByAddress(name, values, request.Scheme, request.Host, request.PathBase)
            : links.GetPathByAddress(name, values);
        if (url is not null)
            return url;

        var names = context.RequestServices.GetRequiredService<IEndpointAddressScheme<string>>();
        var endpoint = names.FindEndpoints(name).OfType<RouteEndpoint>().FirstOrDefault()
            ?? throw new KeyNotFoundException($"Route [{name}] not defined.");

        var pattern = endpoint.RoutePattern;
        var missing = pattern.Parameters
            .Where(p => !p.IsOptional && !p.IsCatchAll && p.Default is null
                && (!values.TryGetValue(p.Name, out var value) || value is null or ""))
            .Select(p => p.Name)
            .ToArray();
        if (missing.Length == 0)
            throw new InvalidOperationException($"Cannot generate a URL for route [{name}] with the supplied values.");

        var noun = missing.Length == 1 ? "parameter" : "parameters";
        var template = pattern.RawText?.TrimStart('/');
        throw new InvalidOperationException(
            $"Missing required {noun} for [Route: {name}] [URI: {template}] [Missing {noun}: {string.Join(", ", missing)}].");
    }
}
