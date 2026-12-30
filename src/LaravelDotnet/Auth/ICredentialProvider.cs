using System.Security.Claims;

namespace LaravelDotnet.Auth;

public interface ICredentialProvider
{
    Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default);

    async Task<CredentialValidationResult?> ValidateCredentialsAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default)
    {
        var principal = await AuthenticateAsync(credentials, cancellationToken);
        return principal is null ? null : new CredentialValidationResult(principal);
    }
}
