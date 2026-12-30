using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed partial class Gate(Func<ClaimsPrincipal?> user, LaravelDotnet.Events.EventDispatcher? events = null)
{
    private readonly Dictionary<string, (Func<ClaimsPrincipal?, IReadOnlyList<object?>, object?> Callback, bool Guests)> abilities = new(StringComparer.Ordinal);
    private readonly List<Func<ClaimsPrincipal?, string, IReadOnlyList<object?>, bool?>> before = [];
    private readonly List<Func<ClaimsPrincipal?, string, bool?, IReadOnlyList<object?>, bool?>> after = [];
    private readonly Dictionary<Type, (Func<ClaimsPrincipal?, string, object, IReadOnlyList<object?>, object?> Callback, bool Guests)> policies = [];
    private AuthorizationResponse? defaultDenialResponse;

    public Gate DefaultDenialResponse(AuthorizationResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        defaultDenialResponse = response;
        return this;
    }

    public Gate Policy<TResource>(IAuthorizationPolicy<TResource> policy, bool allowGuests = false)
    {
        ArgumentNullException.ThrowIfNull(policy);
        policies[typeof(TResource)] = ((principal, ability, resource, arguments) =>
        {
            if (resource is Type resourceType)
            {
                var typeResult = policy.BeforeType(principal, ability, resourceType);
                return typeResult.HasValue ? typeResult.Value : policy.AuthorizeType(principal, ability, resourceType, arguments);
            }
            var typed = (TResource)resource;
            var result = policy.Before(principal, ability, typed);
            if (result.HasValue) return result.Value;
            return policy.Authorize(principal, ability, typed, arguments);
        }, allowGuests);
        return this;
    }

    public Gate After(Func<ClaimsPrincipal?, string, bool?, IReadOnlyList<object?>, bool?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        after.Add(callback);
        return this;
    }

    public Gate ForUser(ClaimsPrincipal? principal)
    {
        var gate = new Gate(() => principal, events);
        foreach (var ability in abilities) gate.abilities.Add(ability.Key, ability.Value);
        gate.before.AddRange(before);
        gate.after.AddRange(after);
        foreach (var policy in policies) gate.policies.Add(policy.Key, policy.Value);
        gate.defaultDenialResponse = defaultDenialResponse;
        return gate;
    }

    public Gate Define(string ability, Func<ClaimsPrincipal?, IReadOnlyList<object?>, bool> callback, bool allowGuests = false)
    {
        ArgumentNullException.ThrowIfNull(callback);
        ArgumentException.ThrowIfNullOrEmpty(ability);
        abilities[ability] = ((principal, arguments) => callback(principal, arguments), allowGuests);
        return this;
    }

    public Gate Define(string ability, Func<ClaimsPrincipal?, IReadOnlyList<object?>, AuthorizationResponse> callback, bool allowGuests = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(ability);
        ArgumentNullException.ThrowIfNull(callback);
        abilities[ability] = ((principal, arguments) => callback(principal, arguments), allowGuests);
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
        try
        {
            var result = Raw(ability, arguments);
            return result as AuthorizationResponse ?? (result is true
                ? AuthorizationResponse.Allow() : defaultDenialResponse ?? AuthorizationResponse.Deny());
        }
        catch (AuthorizationDeniedException exception) { return exception.Response; }
    }

    public object? Raw(string ability, params object?[] arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(ability);
        var principal = user();
        var values = Array.AsReadOnly((object?[])arguments.Clone());
        object? response = null;
        foreach (var callback in before)
        {
            var result = callback(principal, ability, values);
            if (result.HasValue)
            {
                response = result.Value;
                break;
            }
        }
        if (response is null && arguments.FirstOrDefault() is { } resource)
        {
            var type = resource as Type ?? resource.GetType();
            var registration = policies.TryGetValue(type, out var exact)
                ? (Found: true, Policy: exact)
                : policies.Where(pair => pair.Key.IsAssignableFrom(type))
                    .Select(pair => (Found: true, Policy: pair.Value)).FirstOrDefault();
            if (registration.Found && (principal is not null || registration.Policy.Guests))
                response = registration.Policy.Callback(principal, ability, resource, Array.AsReadOnly(arguments.Skip(1).ToArray()));
        }
        if (response is null && abilities.TryGetValue(ability, out var definition) && (principal is not null || definition.Guests))
            response = definition.Callback(principal, values);
        foreach (var callback in after)
        {
            var result = callback(principal, ability, response is AuthorizationResponse decision ? decision.Allowed : (bool?)response, values);
            if (response is null && result.HasValue)
                response = result.Value;
        }
        events?.DispatchEvent(new GateEvaluated(principal, ability, response, values));
        return response;
    }

    public bool Allows(string ability, params object?[] arguments) => Inspect(ability, arguments).Allowed;
    public bool Denies(string ability, params object?[] arguments) => !Allows(ability, arguments);
    public AuthorizationResponse Authorize(string ability, params object?[] arguments) => Inspect(ability, arguments).Authorize();
    public bool Has(string ability) => abilities.ContainsKey(ability);
    public bool Check(IEnumerable<string> names, params object?[] arguments) => names.All(name => Allows(name, arguments));
    public bool Any(IEnumerable<string> names, params object?[] arguments) => names.Any(name => Allows(name, arguments));
    public bool None(IEnumerable<string> names, params object?[] arguments) => !Any(names, arguments);
}
