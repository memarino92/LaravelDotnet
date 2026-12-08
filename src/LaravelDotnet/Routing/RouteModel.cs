using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Routing;

/// <summary>Looks up an incoming route value using the default model key or an explicit binding field.</summary>
public interface IRouteModelResolver<T> where T : class
{
    ValueTask<T?> ResolveAsync(string key, string? bindingField, CancellationToken cancellationToken);
}

internal interface IRouteModelArgument
{
    bool IsMissing { get; }
}

/// <summary>A handler parameter resolved from the route segment with the same name.</summary>
public sealed class RouteModel<T> : IRouteModelArgument where T : class
{
    private readonly T? model;
    private RouteModel(T? model) => this.model = model;
    bool IRouteModelArgument.IsMissing => model is null;
    public T Value => model ?? throw new InvalidOperationException("The route model could not be resolved.");

    public static async ValueTask<RouteModel<T>?> BindAsync(HttpContext context, ParameterInfo parameter)
    {
        var name = parameter.Name!;
        var route = context.Request.RouteValues;
        if (!route.TryGetValue(name, out var raw))
        {
            name = JsonNamingPolicy.SnakeCaseLower.ConvertName(name);
            route.TryGetValue(name, out raw);
        }
        if (raw is null)
            return null;
        if (raw is T existing)
            return new RouteModel<T>(existing);

        var endpoint = context.GetEndpoint() as RouteEndpoint;
        var fields = endpoint?.Metadata.GetMetadata<RouteUri>()?.BindingFields;
        var routeName = endpoint?.RoutePattern.GetParameter(name)?.Name ?? name;
        var resolver = context.RequestServices.GetRequiredService<IRouteModelResolver<T>>();
        var resolved = await resolver.ResolveAsync(raw.ToString()!, fields?.GetValueOrDefault(routeName), context.RequestAborted);
        return new RouteModel<T>(resolved);
    }
}
