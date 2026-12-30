using System.Security.Claims;

namespace LaravelDotnet.Auth;

public interface IUserTokenProvider
{
    Task<ClaimsPrincipal?> RetrieveByTokenAsync(string storageKey, string token, CancellationToken cancellationToken = default);
}
