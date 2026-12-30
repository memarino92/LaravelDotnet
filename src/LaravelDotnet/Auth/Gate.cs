using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed class Gate(Func<ClaimsPrincipal?> user)
{
    private readonly Dictionary<string, (Func<ClaimsPrincipal?, IReadOnlyList<object?>, AuthorizationResponse> Callback, bool Guests)> abilities = new(StringComparer.Ordinal);
    private readonly List<Func<ClaimsPrincipal?, string, IReadOnlyList<object?>, bool?>> before = [];
    private readonly List<Func<ClaimsPrincipal?, string, bool?, IReadOnlyList<object?>, bool?>> after = [];

    public Gate After(Func<ClaimsPrincipal?, string, bool?, IReadOnlyList<object?>, bool?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        after.Add(callback);
        return this;
    }

    public Gate ForUser(ClaimsPrincipal? principal)
    {
        var gate = new Gate(() => principal);
        foreach (var ability in abilities) gate.abilities.Add(ability.Key, ability.Value);
        gate.before.AddRange(before);
        gate.after.AddRange(after);
        return gate;
    }

    public Gate Define(string ability, Func<ClaimsPrincipal?, IReadOnlyList<object?>, bool> callback, bool allowGuests = false)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return Define(ability, (principal, arguments) => callback(principal, arguments) ? AuthorizationResponse.Allow() : AuthorizationResponse.Deny(), allowGuests);
    }

    public Gate Define(string ability, Func<ClaimsPrincipal?, IReadOnlyList<object?>, AuthorizationResponse> callback, bool allowGuests = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(ability);
        ArgumentNullException.ThrowIfNull(callback);
        abilities[ability] = (callback, allowGuests);
        return this;
    }

    public Gate Before(Func<ClaimsPrincipal?, string, IReadOnlyList<object?>, bool?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        before.Add(callback);
        return this;
    }

    public AuthorizationResponse Inspect(string ability, params object?[] arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(ability);
        var principal = user();
        var values = Array.AsReadOnly(arguments);
        AuthorizationResponse? response = null;
        foreach (var callback in before)
        {
            var result = callback(principal, ability, values);
            if (result.HasValue)
            {
                response = result.Value ? AuthorizationResponse.Allow() : AuthorizationResponse.Deny();
                break;
            }
        }
        if (response is null && abilities.TryGetValue(ability, out var definition) && (principal is not null || definition.Guests))
            response = definition.Callback(principal, values);
        foreach (var callback in after)
        {
            var result = callback(principal, ability, response?.Allowed, values);
            if (response is null && result.HasValue)
                response = result.Value ? AuthorizationResponse.Allow() : AuthorizationResponse.Deny();
        }
        return response ?? AuthorizationResponse.Deny();
    }

    public bool Allows(string ability, params object?[] arguments) => Inspect(ability, arguments).Allowed;
    public bool Denies(string ability, params object?[] arguments) => !Allows(ability, arguments);
    public AuthorizationResponse Authorize(string ability, params object?[] arguments) => Inspect(ability, arguments).Authorize();
    public bool Has(string ability) => abilities.ContainsKey(ability);
    public bool Check(IEnumerable<string> names, params object?[] arguments) => names.All(name => Allows(name, arguments));
    public bool Any(IEnumerable<string> names, params object?[] arguments) => names.Any(name => Allows(name, arguments));
    public bool None(IEnumerable<string> names, params object?[] arguments) => !Any(names, arguments);
}
