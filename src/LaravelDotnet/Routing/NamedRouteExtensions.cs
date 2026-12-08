using System.Collections;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Routing;

public static class NamedRouteExtensions
{
    /// <summary>Generates a URL for an endpoint registered with WithName.</summary>
    public static string RouteUrl(this HttpContext context, string name, object? parameters = null, bool absolute = true)
    {
        if (parameters is not null && Type.GetTypeCode(parameters.GetType()) != TypeCode.Object)
            return context.RouteUrl(name, [parameters], absolute);

        // Keep dictionaries and sequences of named pairs on the RouteValueDictionary path.
        if (parameters is IList list && parameters is not IEnumerable<KeyValuePair<string, object?>>
            && parameters is not IEnumerable<KeyValuePair<string, string?>>)
            return context.RouteUrl(name, list.Cast<object?>().ToArray(), absolute);

        return context.RouteUrl(name, positional: null, absolute, named: parameters);
    }

    /// <summary>Fills route parameters from positional values and any explicitly named values.</summary>
    public static string RouteUrl(this HttpContext context, string name, IReadOnlyList<object?>? positional,
        bool absolute = true, object? named = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(name);

        var names = context.RequestServices.GetRequiredService<IEndpointAddressScheme<string>>();
        var endpoint = names.FindEndpoints(name).OfType<RouteEndpoint>().FirstOrDefault()
            ?? throw new KeyNotFoundException($"Route [{name}] not defined.");
        var pattern = endpoint.RoutePattern;
        var values = new RouteValueDictionary(named);
        var extraQuery = positional is { Count: > 0 } ? BindPositions(pattern, values, positional) : "";
        var links = context.RequestServices.GetRequiredService<LinkGenerator>();
        var request = context.Request;
        // Use the explicit-address overloads so the current request's route values cannot fill missing parameters.
        var url = absolute
            ? links.GetUriByAddress(name, values, request.Scheme, request.Host, request.PathBase)
            : links.GetPathByAddress(name, values);
        if (url is not null)
            return extraQuery.Length == 0 ? url : url + (url.Contains('?') ? "&" : "?") + extraQuery;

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

    private static string BindPositions(RoutePattern pattern, RouteValueDictionary values, IReadOnlyList<object?> positional)
    {
        var open = pattern.Parameters.Where(p => !values.TryGetValue(p.Name, out var value) || value is null or "").ToArray();
        var required = open.Where(p => !p.IsOptional && !p.IsCatchAll && p.Default is null).ToArray();
        // Laravel first satisfies an exact match for the required slots. Otherwise it fills
        // from the first required slot, moving left if more values need room.
        var start = required.Length == 0 ? open.Length - positional.Count :
            Math.Min(Array.IndexOf(open, required[0]), open.Length - positional.Count);
        var slots = required.Length == positional.Count ? required : open.Skip(Math.Max(start, 0));
        var index = 0;
        foreach (var slot in slots)
        {
            if (index == positional.Count)
                break;
            values[slot.Name] = positional[index++];
        }

        return string.Join("&", positional.Skip(index).Select(value =>
            Uri.EscapeDataString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""))).Trim('&');
    }
}
