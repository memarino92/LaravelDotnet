using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed class Gate(Func<ClaimsPrincipal?> user)
{
    private readonly Dictionary<string, (Func<ClaimsPrincipal?, IReadOnlyList<object?>, AuthorizationResponse> Callback, bool Guests)> abilities = new(StringComparer.Ordinal);
    private readonly List<Func<ClaimsPrincipal?, string, IReadOnlyList<object?>, bool?>> before = [];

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
        var principal = user();
        var values = Array.AsReadOnly(arguments);
        foreach (var callback in before)
        {
            var result = callback(principal, ability, values);
            if (result.HasValue) return result.Value ? AuthorizationResponse.Allow() : AuthorizationResponse.Deny();
        }
        if (!abilities.TryGetValue(ability, out var definition) || (principal is null && !definition.Guests))
            return AuthorizationResponse.Deny();
        return definition.Callback(principal, values);
    }

    public bool Allows(string ability, params object?[] arguments) => Inspect(ability, arguments).Allowed;
    public bool Denies(string ability, params object?[] arguments) => !Allows(ability, arguments);
    public AuthorizationResponse Authorize(string ability, params object?[] arguments) => Inspect(ability, arguments).Authorize();
    public bool Has(string ability) => abilities.ContainsKey(ability);
}
