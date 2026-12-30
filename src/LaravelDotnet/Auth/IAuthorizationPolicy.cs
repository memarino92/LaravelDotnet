using System.Security.Claims;

namespace LaravelDotnet.Auth;

public interface IAuthorizationPolicy<in TResource>
{
    bool? Before(ClaimsPrincipal? user, string ability, TResource resource) => null;
    AuthorizationResponse? Authorize(ClaimsPrincipal? user, string ability, TResource resource, IReadOnlyList<object?> arguments);
}
