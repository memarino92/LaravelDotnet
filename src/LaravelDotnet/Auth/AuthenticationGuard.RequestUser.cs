using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed partial class AuthenticationGuard
{
    public Task<bool> OnceAsync(ICredentialProvider provider, IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default) =>
        AttemptCoreAsync(provider, credentials, null, remember: false, cancellationToken, persist: false);

    public AuthenticationGuard SetUser(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        SetCurrentUser(principal);
        events?.DispatchEvent(new AuthenticationAuthenticated(scheme, principal));
        return this;
    }

    public AuthenticationGuard ForgetUser()
    {
        user = null;
        resolved = false;
        return this;
    }

    private void SetCurrentUser(ClaimsPrincipal principal)
    {
        user = principal;
        resolved = true;
        context.User = principal;
    }
}
