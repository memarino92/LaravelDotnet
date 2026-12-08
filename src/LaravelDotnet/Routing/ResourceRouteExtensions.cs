using LaravelDotnet.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LaravelDotnet.Routing;

/// <summary>Endpoint handlers for a resource. Omitted handlers leave their routes unregistered.</summary>
public sealed record ResourceActions(Delegate? Index = null, Delegate? Create = null, Delegate? Store = null,
    Delegate? Show = null, Delegate? Edit = null, Delegate? Update = null, Delegate? Destroy = null)
{
    public string? ResourceName { get; init; }
    public bool Shallow { get; init; }
    public IReadOnlyDictionary<string, string>? Names { get; init; }
}

public enum SingletonMode { Default, Creatable, Destroyable }

/// <summary>URL segments used for resource form pages in this application.</summary>
public sealed class ResourceVerbs
{
    public string Create { get; set; } = "create";
    public string Edit { get; set; } = "edit";
}

public static class ResourceRouteExtensions
{
    private sealed class CustomResourceName;

    public static RouteGroupBuilder MapLaravelResourceGroup(this IEndpointRouteBuilder endpoints, string path) =>
        endpoints.MapLaravelResourceGroup(path, MemberName(path));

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
        ResourceActions actions) => endpoints.MapLaravelApiResource(path, MemberName(path), actions);

    public static RouteGroupBuilder MapLaravelApiResource(this IEndpointRouteBuilder endpoints, string path,
        string parameter, ResourceActions actions) =>
        endpoints.MapLaravelResource(path, parameter, WithoutPages(actions));

    private static ResourceActions WithoutPages(ResourceActions actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        return actions with { Create = null, Edit = null };
    }

    public static RouteGroupBuilder MapLaravelResource(this IEndpointRouteBuilder endpoints, string path,
        ResourceActions actions) => endpoints.MapLaravelResource(path, MemberName(path), actions);

    private static string MemberName(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        path = path.TrimEnd('/');
        var last = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('.'));
        return Str.Singular(path[(last + 1)..]).Replace('-', '_');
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
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        path = path.Trim('/');
        var prefixLength = path.LastIndexOf('/') + 1;
        var lastDot = path.LastIndexOf('.');
        var shallow = actions.Shallow && lastDot >= prefixLength;
        // Both route groups inherit conventions applied to the returned registration.
        var shared = shallow ? endpoints.MapGroup("") : null;
        var group = ResourceGroup(shared ?? endpoints, path, actions);
        var members = shared is null ? group : ResourceGroup(shared, path[..prefixLength] + path[(lastDot + 1)..], actions);
        var verbs = endpoints.ServiceProvider.GetService<IOptions<ResourceVerbs>>()?.Value ?? new ResourceVerbs();
        if (actions.Index is { } index) group.MapLaravelGet("", index).WithName("index");
        if (actions.Create is { } create) group.MapLaravelGet("/" + verbs.Create, create).WithName("create");
        if (actions.Store is { } store) group.MapLaravelPost("", store).WithName("store");
        // A singleton's show URL identifies its parent; only edit, update and destroy become shallow.
        if (actions.Show is { } show) (member.Length == 0 ? group : members).MapLaravelGet(member, show).WithName("show");
        if (actions.Edit is { } edit) members.MapLaravelGet(member + "/" + verbs.Edit, edit).WithName("edit");
        if (actions.Update is { } update) members.MapLaravelMatch(member, ["PUT", "PATCH"], update).WithName("update");
        if (actions.Destroy is { } destroy) members.MapLaravelDelete(member, destroy).WithName("destroy");
        return shared ?? group;
    }

    private static RouteGroupBuilder ResourceGroup(IEndpointRouteBuilder endpoints, string path, ResourceActions? actions = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        path = path.Trim('/');
        var prefixLength = path.LastIndexOf('/') + 1;
        var name = path[prefixLength..];
        var segments = name.Split('.');
        if (segments.Any(string.IsNullOrEmpty))
            throw new ArgumentException("Supply a resource name for each level of the path.", nameof(path));
        if (segments.Length > 1)
        {
            var parents = segments[..^1].Select(segment => segment + "/{" + MemberName(segment) + "}");
            path = path[..prefixLength] + string.Join('/', parents) + "/" + segments[^1];
        }
        var group = endpoints.MapGroup("/" + path);
        var overrides = actions?.Names?.ToDictionary(StringComparer.Ordinal);
        var resourceName = actions?.ResourceName;
        ((IEndpointConventionBuilder)group).Finally(endpoint =>
        {
            if (endpoint.Metadata.OfType<CustomResourceName>().Any()) return;
            var action = endpoint.Metadata.OfType<IEndpointNameMetadata>().LastOrDefault()?.EndpointName;
            if (action is null) return;
            var custom = overrides?.GetValueOrDefault(action);
            RouteNameExtensions.SetName(endpoint, custom ?? (resourceName ?? name) + "." + action);
            if (custom is not null || resourceName is not null) endpoint.Metadata.Add(new CustomResourceName());
        });
        return group;
    }
}
