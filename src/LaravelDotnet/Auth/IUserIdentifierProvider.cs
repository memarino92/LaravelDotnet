using System.Security.Claims;

namespace LaravelDotnet.Auth;

public interface IUserIdentifierProvider
{
    Task<ClaimsPrincipal?> RetrieveByIdAsync(object identifier, CancellationToken cancellationToken = default);
}
