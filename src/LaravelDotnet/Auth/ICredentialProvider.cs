using System.Security.Claims;

namespace LaravelDotnet.Auth;

public interface ICredentialProvider
{
    Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default);
}
