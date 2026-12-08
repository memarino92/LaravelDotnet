using LaravelDotnet.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Routing;

public static class RouteMetadataExtensions
{
    private sealed record Metadata(Dictionary<string, object?> Values);

    public static T WithRouteMetadata<T>(this T builder, IReadOnlyDictionary<string, object?> values)
        where T : IEndpointConventionBuilder => Register(builder, values, replace: false);

    public static T SetRouteMetadata<T>(this T builder, IReadOnlyDictionary<string, object?> values)
        where T : IEndpointConventionBuilder => Register(builder, values, replace: true);

    public static Dictionary<string, object?> GetRouteMetadata(this HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<Metadata>() is { } source ? Arr.CopyMap(source.Values) : new();

    public static object? GetRouteMetadata(this HttpContext context, string key, object? fallback = null)
    {
        var source = context.GetEndpoint()?.Metadata.GetMetadata<Metadata>();
        return Arr.TryGet(source?.Values, key, out var value) ? Arr.Copy(value) : fallback;
    }

    private static T Register<T>(T builder, IReadOnlyDictionary<string, object?> values, bool replace)
        where T : IEndpointConventionBuilder
    {
        var snapshot = Arr.CopyMap(values);
        builder.Add(endpoint =>
        {
            var parent = endpoint.Metadata.OfType<Metadata>().LastOrDefault();
            endpoint.Metadata.Add(new Metadata(replace || parent is null ? snapshot : Merge(parent.Values, snapshot)));
        });
        return builder;
    }

    private static Dictionary<string, object?> Merge(Dictionary<string, object?> parent, Dictionary<string, object?> child)
    {
        var result = new Dictionary<string, object?>(parent, StringComparer.Ordinal);
        foreach (var (key, value) in child)
        {
            if (value is Dictionary<string, object?> childMap && IsAssociative(childMap) &&
                parent.GetValueOrDefault(key) is Dictionary<string, object?> parentMap && IsAssociative(parentMap))
                result[key] = Merge(parentMap, childMap);
            else
                result[key] = value;
        }
        return result;
    }

    private static bool IsAssociative(Dictionary<string, object?> map) =>
        map.Keys.Where((key, position) => !Arr.TryIndex(key, out var index) || index != position).Any();
}
