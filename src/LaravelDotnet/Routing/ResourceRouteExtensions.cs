using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace LaravelDotnet.Routing;

/// <summary>Endpoint handlers for a resource. Omitted handlers leave their routes unregistered.</summary>
public sealed record ResourceActions(Delegate? Index = null, Delegate? Create = null, Delegate? Store = null,
    Delegate? Show = null, Delegate? Edit = null, Delegate? Update = null, Delegate? Destroy = null);

public static class ResourceRouteExtensions
{
    public static RouteGroupBuilder MapLaravelApiResource(this IEndpointRouteBuilder endpoints, string path,
        string parameter, ResourceActions actions) =>
        endpoints.MapLaravelResource(path, parameter, actions with { Create = null, Edit = null });

    public static RouteGroupBuilder MapLaravelResource(this IEndpointRouteBuilder endpoints, string path,
        string parameter, ResourceActions actions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(parameter);
        ArgumentNullException.ThrowIfNull(actions);
        path = path.Trim('/');
        var name = path[(path.LastIndexOf('/') + 1)..];
        if (name.Length == 0 || path.Contains('.'))
            throw new ArgumentException("Supply a resource path such as users or admin/users.", nameof(path));
        var member = "/{" + parameter + "}";
        var group = endpoints.MapGroup("/" + path).WithNamePrefix(name + ".");
        if (actions.Index is { } index) group.MapLaravelGet("", index).WithName("index");
        if (actions.Create is { } create) group.MapLaravelGet("/create", create).WithName("create");
        if (actions.Store is { } store) group.MapLaravelPost("", store).WithName("store");
        if (actions.Show is { } show) group.MapLaravelGet(member, show).WithName("show");
        if (actions.Edit is { } edit) group.MapLaravelGet(member + "/edit", edit).WithName("edit");
        if (actions.Update is { } update) group.MapLaravelMatch(member, ["PUT", "PATCH"], update).WithName("update");
        if (actions.Destroy is { } destroy) group.MapLaravelDelete(member, destroy).WithName("destroy");
        return group;
    }
}
