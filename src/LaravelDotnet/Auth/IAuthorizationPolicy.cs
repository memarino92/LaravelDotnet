using System.Security.Claims;

namespace LaravelDotnet.Auth;

public interface IAuthorizationPolicy<in TResource>
{
    bool? Before(ClaimsPrincipal? user, string ability, TResource resource) => null;
    AuthorizationResponse? Authorize(ClaimsPrincipal? user, string ability, TResource resource, IReadOnlyList<object?> arguments) => null;
    bool? BeforeType(ClaimsPrincipal? user, string ability, Type resourceType) => null;
    AuthorizationResponse? AuthorizeType(ClaimsPrincipal? user, string ability, Type resourceType, IReadOnlyList<object?> arguments) => null;
}
