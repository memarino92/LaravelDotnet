using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed partial class Gate
{
    private static readonly IReadOnlyDictionary<string, string> ResourceAbilities = new Dictionary<string, string>
    {
        ["viewAny"] = "viewAny", ["view"] = "view", ["create"] = "create", ["update"] = "update", ["delete"] = "delete"
    };

    public Gate Resource(string name, Func<ClaimsPrincipal?, string, IReadOnlyList<object?>, bool> callback,
        IReadOnlyDictionary<string, string>? abilities = null, bool allowGuests = false)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return RegisterResource(name, (principal, method, arguments) => callback(principal, method, arguments), abilities, allowGuests);
    }

    public Gate Resource(string name, Func<ClaimsPrincipal?, string, IReadOnlyList<object?>, AuthorizationResponse> callback,
        IReadOnlyDictionary<string, string>? abilities = null, bool allowGuests = false)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return RegisterResource(name, (principal, method, arguments) => callback(principal, method, arguments), abilities, allowGuests);
    }

    private Gate RegisterResource(string name, Func<ClaimsPrincipal?, string, IReadOnlyList<object?>, object?> callback,
        IReadOnlyDictionary<string, string>? mapping, bool allowGuests)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var entries = (mapping is { Count: > 0 } ? mapping : ResourceAbilities).ToArray();
        foreach (var (ability, method) in entries)
        {
            ArgumentException.ThrowIfNullOrEmpty(ability);
            ArgumentException.ThrowIfNullOrEmpty(method);
        }
        foreach (var (ability, method) in entries)
            abilities[name + "." + ability] = ((principal, arguments) => callback(principal, method, arguments), allowGuests);
        return this;
    }
}
