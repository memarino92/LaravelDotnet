using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace LaravelDotnet.Routing;

/// <summary>Endpoint handlers for a resource. Omitted handlers leave their routes unregistered.</summary>
public sealed record ResourceActions(Delegate? Index = null, Delegate? Create = null, Delegate? Store = null,
    Delegate? Show = null, Delegate? Edit = null, Delegate? Update = null, Delegate? Destroy = null);

public enum SingletonMode { Default, Creatable, Destroyable }

public static class ResourceRouteExtensions
{
    /// <summary>Groups nested resources under a named member of a parent resource.</summary>
    public static RouteGroupBuilder MapLaravelResourceGroup(this IEndpointRouteBuilder endpoints, string path, string parameter)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parameter);
        var root = ResourceGroup(endpoints, path);
        var member = RouteUri.Parse("/{" + parameter + "}");
        var group = root.MapGroup(member.Template);
        if (member.BindingFields.Count != 0)
        {
            ((IEndpointConventionBuilder)group).Finally(endpoint =>
            {
                if (endpoint is not RouteEndpointBuilder route) return;
                var child = endpoint.Metadata.OfType<RouteUri>().LastOrDefault();
                endpoint.Metadata.Add(member.WithChildBindings(route.RoutePattern.RawText!, child));
            });
        }
        return group;
    }

    public static RouteGroupBuilder MapLaravelSingleton(this IEndpointRouteBuilder endpoints, string path,
        ResourceActions actions, SingletonMode mode = SingletonMode.Default)
    {
        ArgumentNullException.ThrowIfNull(actions);
        var enabled = mode switch
        {
            SingletonMode.Default => actions with { Index = null, Create = null, Store = null, Destroy = null },
            SingletonMode.Destroyable => actions with { Index = null, Create = null, Store = null },
            SingletonMode.Creatable => actions with { Index = null },
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
        return MapActions(endpoints, path, "", enabled);
    }

    public static RouteGroupBuilder MapLaravelApiSingleton(this IEndpointRouteBuilder endpoints, string path,
        ResourceActions actions, SingletonMode mode = SingletonMode.Default) =>
        endpoints.MapLaravelSingleton(path, WithoutPages(actions), mode);

    public static RouteGroupBuilder MapLaravelApiResource(this IEndpointRouteBuilder endpoints, string path,
        string parameter, ResourceActions actions) =>
        endpoints.MapLaravelResource(path, parameter, WithoutPages(actions));

    private static ResourceActions WithoutPages(ResourceActions actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        return actions with { Create = null, Edit = null };
    }

    public static RouteGroupBuilder MapLaravelResource(this IEndpointRouteBuilder endpoints, string path,
        string parameter, ResourceActions actions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parameter);
        return MapActions(endpoints, path, "/{" + parameter + "}", actions);
    }

    private static RouteGroupBuilder MapActions(IEndpointRouteBuilder endpoints, string path, string member, ResourceActions actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        var group = ResourceGroup(endpoints, path);
        if (actions.Index is { } index) group.MapLaravelGet("", index).WithName("index");
        if (actions.Create is { } create) group.MapLaravelGet("/create", create).WithName("create");
        if (actions.Store is { } store) group.MapLaravelPost("", store).WithName("store");
        if (actions.Show is { } show) group.MapLaravelGet(member, show).WithName("show");
        if (actions.Edit is { } edit) group.MapLaravelGet(member + "/edit", edit).WithName("edit");
        if (actions.Update is { } update) group.MapLaravelMatch(member, ["PUT", "PATCH"], update).WithName("update");
        if (actions.Destroy is { } destroy) group.MapLaravelDelete(member, destroy).WithName("destroy");
        return group;
    }

    private static RouteGroupBuilder ResourceGroup(IEndpointRouteBuilder endpoints, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        path = path.Trim('/');
        var name = path[(path.LastIndexOf('/') + 1)..];
        if (name.Length == 0 || path.Contains('.'))
            throw new ArgumentException("Supply a resource path such as users or admin/users.", nameof(path));
        return endpoints.MapGroup("/" + path).WithNamePrefix(name + ".");
    }
}
