using System.Collections;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Routing;

public static class NamedRouteExtensions
{
    private sealed class RequestDefaults : RouteValueDictionary { }

    /// <summary>Checks that every supplied name belongs to a registered route.</summary>
    public static bool HasNamedRoute(this HttpContext context, params string[] names)
    {
        ArgumentNullException.ThrowIfNull(context);
        var scheme = context.RequestServices.GetRequiredService<IEndpointAddressScheme<string>>();
        return names.All(name => FindNamedRoute(scheme, name) is not null);
    }

    private static RouteEndpoint? FindNamedRoute(IEndpointAddressScheme<string> scheme, string name) =>
        scheme.FindEndpoints(name).OfType<RouteEndpoint>().FirstOrDefault();

    /// <summary>Merges named URL defaults for links generated during this request.</summary>
    public static void SetRouteUrlDefaults(this HttpContext context, object defaults)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(defaults);
        var current = context.Features.Get<RequestDefaults>() ?? new RequestDefaults();
        foreach (var (name, value) in new RouteValueDictionary(defaults))
            current[name] = value;
        context.Features.Set(current);
    }

    /// <summary>Generates a URL for an endpoint registered with WithName.</summary>
    public static string RouteUrl(this HttpContext context, string name, object? parameters = null, bool absolute = true)
    {
        if (parameters is IUrlRoutable || (parameters is not null && Type.GetTypeCode(parameters.GetType()) != TypeCode.Object))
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
        var endpoint = FindNamedRoute(names, name)
            ?? throw new KeyNotFoundException($"Route [{name}] not defined.");
        var pattern = endpoint.RoutePattern;
        var values = new RouteValueDictionary(named);
        var defaults = GetRouteDefaults(context, endpoint);
        var extraQuery = positional is { Count: > 0 } ? BindPositions(pattern, values, positional, defaults) : "";
        if (defaults is not null)
        {
            foreach (var (key, fallback) in defaults)
                if (!values.TryGetValue(key, out var value) || value is null or "")
                    values[key] = fallback;
        }
        if (endpoint.Metadata.GetMetadata<RouteUri>() is { } route)
        {
            foreach (var (nameInTemplate, field) in route.BindingFields)
                if (values.TryGetValue(nameInTemplate, out var value) && value is IUrlRoutable model)
                    values[nameInTemplate] = model.GetRouteKey(field);
        }
        foreach (var (key, value) in values)
        {
            if (value is IUrlRoutable model)
                values[key] = model.GetRouteKey();
        }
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

    private static RouteValueDictionary? GetRouteDefaults(HttpContext context, RouteEndpoint endpoint)
    {
        if (context.Features.Get<RequestDefaults>() is not { } current)
            return null;

        var defaults = new RouteValueDictionary();
        var fields = endpoint.Metadata.GetMetadata<RouteUri>()?.BindingFields;
        foreach (var parameter in endpoint.RoutePattern.Parameters)
        {
            var name = parameter.Name;
            var key = fields is not null && fields.TryGetValue(name, out var field) ? $"{name}:{field}" : name;
            if (current.TryGetValue(key, out var value) && value is not null)
                defaults[name] = value;
        }
        return defaults;
    }

    private static string BindPositions(RoutePattern pattern, RouteValueDictionary values, IReadOnlyList<object?> positional,
        RouteValueDictionary? defaults)
    {
        var open = pattern.Parameters.Where(p => !values.TryGetValue(p.Name, out var value) || value is null or "").ToArray();
        var required = open.Where(p => !p.IsOptional && !p.IsCatchAll && p.Default is null
            && defaults?.ContainsKey(p.Name) != true).ToArray();
        // Laravel first satisfies an exact match for the required slots. Otherwise it fills
        // from the first required slot, moving left if more values need room.
        IEnumerable<RoutePatternParameterPart> slots;
        if (required.Length == positional.Count)
            slots = required;
        else if (required.Length == 0)
            slots = open.TakeLast(positional.Count);
        else
        {
            var firstRequired = pattern.Parameters.TakeWhile(p => p != required[0]).Count();
            var offset = Math.Clamp(open.Length - positional.Count, 0, firstRequired);
            slots = pattern.Parameters.Skip(offset).Where(open.Contains);
        }
        var index = 0;
        foreach (var slot in slots)
        {
            if (index == positional.Count)
                break;
            values[slot.Name] = positional[index++];
        }

        return string.Join("&", positional.Skip(index).Select(value =>
            Uri.EscapeDataString(Convert.ToString(value is IUrlRoutable model ? model.GetRouteKey() : value,
                CultureInfo.InvariantCulture) ?? ""))).Trim('&');
    }
}
