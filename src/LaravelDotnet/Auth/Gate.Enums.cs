using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed partial class Gate
{
    internal static string AbilityName(Enum ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        var name = Enum.GetName(ability.GetType(), ability)
            ?? throw new ArgumentException("An ability must be a named enum value.", nameof(ability));
        var value = ability.GetType().GetField(name)!.GetCustomAttribute<EnumMemberAttribute>()?.Value ?? name;
        ArgumentException.ThrowIfNullOrEmpty(value);
        return value;
    }

    private static string AbilityName(object ability) => ability switch
    {
        string name => name,
        Enum value => AbilityName(value),
        _ => throw new ArgumentException("Abilities must be strings or named enum values.", nameof(ability))
    };

    public Gate Define(Enum ability, Func<ClaimsPrincipal?, IReadOnlyList<object?>, bool> callback, bool allowGuests = false) =>
        Define(AbilityName(ability), callback, allowGuests);
    public Gate Define(Enum ability, Func<ClaimsPrincipal?, IReadOnlyList<object?>, AuthorizationResponse> callback, bool allowGuests = false) =>
        Define(AbilityName(ability), callback, allowGuests);
    public object? Raw(Enum ability, params object?[] arguments) => Raw(AbilityName(ability), arguments);
    public AuthorizationResponse Inspect(Enum ability, params object?[] arguments) => Inspect(AbilityName(ability), arguments);
    public AuthorizationResponse Authorize(Enum ability, params object?[] arguments) => Authorize(AbilityName(ability), arguments);
    public bool Allows(Enum ability, params object?[] arguments) => Allows(AbilityName(ability), arguments);
    public bool Denies(Enum ability, params object?[] arguments) => Denies(AbilityName(ability), arguments);
    public bool Has(Enum ability) => Has(AbilityName(ability));
    public bool Check(string ability, params object?[] arguments) => Allows(ability, arguments);
    public bool Check(Enum ability, params object?[] arguments) => Allows(ability, arguments);
    public bool Any(string ability, params object?[] arguments) => Allows(ability, arguments);
    public bool Any(Enum ability, params object?[] arguments) => Allows(ability, arguments);
    public bool None(string ability, params object?[] arguments) => Denies(ability, arguments);
    public bool None(Enum ability, params object?[] arguments) => Denies(ability, arguments);
    public bool Allows(IEnumerable<string> names, params object?[] arguments) => Check(names, arguments);
    public bool Allows(IEnumerable<object> names, params object?[] arguments) => Check(names, arguments);
    public bool Denies(IEnumerable<string> names, params object?[] arguments) => !Check(names, arguments);
    public bool Denies(IEnumerable<object> names, params object?[] arguments) => !Check(names, arguments);
    public bool Has(IEnumerable<string> names) => names.All(Has);
    public bool Has(IEnumerable<object> names) => names.All(name => Has(AbilityName(name)));
    public bool Check(IEnumerable<object> names, params object?[] arguments) => names.All(name => Allows(AbilityName(name), arguments));
    public bool Any(IEnumerable<object> names, params object?[] arguments) => names.Any(name => Allows(AbilityName(name), arguments));
    public bool None(IEnumerable<object> names, params object?[] arguments) => !Any(names, arguments);
    public bool Has<TAbility>(IEnumerable<TAbility> names) where TAbility : struct, Enum => names.All(name => Has(name));
    public bool Allows<TAbility>(IEnumerable<TAbility> names, params object?[] arguments) where TAbility : struct, Enum => Check(names, arguments);
    public bool Denies<TAbility>(IEnumerable<TAbility> names, params object?[] arguments) where TAbility : struct, Enum => !Check(names, arguments);
    public bool Check<TAbility>(IEnumerable<TAbility> names, params object?[] arguments) where TAbility : struct, Enum =>
        names.All(name => Allows(name, arguments));
    public bool Any<TAbility>(IEnumerable<TAbility> names, params object?[] arguments) where TAbility : struct, Enum =>
        names.Any(name => Allows(name, arguments));
    public bool None<TAbility>(IEnumerable<TAbility> names, params object?[] arguments) where TAbility : struct, Enum => !Any(names, arguments);
}
