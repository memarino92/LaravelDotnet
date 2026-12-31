using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Auth;

public sealed partial class AuthenticationGuard(HttpContext context, string? scheme = null,
    LaravelDotnet.Events.EventDispatcher? events = null)
{
    private bool resolved;
    private ClaimsPrincipal? user;
    internal string? Scheme => scheme;
    public bool RehashOnLogin { get; set; } = true;
    public bool HasUser => user is not null;

    public async Task<ClaimsPrincipal> AuthenticateAsync() =>
        await UserAsync() ?? throw new AuthenticationRequiredException();

    public Task<bool> AttemptAsync(ICredentialProvider provider, IReadOnlyDictionary<string, object?> credentials,
        bool remember = false, CancellationToken cancellationToken = default) =>
        AttemptCoreAsync(provider, credentials, null, remember, cancellationToken);

    private async Task<bool> AttemptCoreAsync(ICredentialProvider provider, IReadOnlyDictionary<string, object?> credentials,
        IEnumerable<Func<ClaimsPrincipal, AuthenticationGuard, CancellationToken, Task<bool>>>? conditions,
        bool remember, CancellationToken cancellationToken, bool persist = true)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();
        var snapshot = new System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(new Dictionary<string, object?>(credentials));
        events?.DispatchEvent(new AuthenticationAttempting(scheme, snapshot, remember));
        var validation = await provider.ValidateCredentialsAsync(credentials, cancellationToken);
        if (validation is null)
        {
            events?.DispatchEvent(new AuthenticationFailed(scheme, snapshot));
            return false;
        }
        events?.DispatchEvent(new AuthenticationValidated(scheme, validation.Principal));
        cancellationToken.ThrowIfCancellationRequested();
        if (conditions is not null)
            foreach (var condition in conditions)
            {
                ArgumentNullException.ThrowIfNull(condition);
                cancellationToken.ThrowIfCancellationRequested();
                var allowed = await condition(validation.Principal, this, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!allowed)
                {
                    events?.DispatchEvent(new AuthenticationFailed(scheme, snapshot));
                    return false;
                }
            }
        if (RehashOnLogin) await validation.RehashPasswordIfRequiredAsync(cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (persist) await LoginAsync(validation.Principal, remember);
        else SetUser(validation.Principal);
        return true;
    }

    public async Task<bool> ValidateAsync(ICredentialProvider provider, IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();
        var validation = await provider.ValidateCredentialsAsync(credentials, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (validation is null) return false;
        events?.DispatchEvent(new AuthenticationValidated(scheme, validation.Principal));
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    public async Task<ClaimsPrincipal?> UserAsync()
    {
        if (resolved) return user;
        var result = await context.AuthenticateAsync(scheme);
        user = result.Succeeded ? result.Principal : null;
        resolved = true;
        if (user is not null) events?.DispatchEvent(new AuthenticationAuthenticated(scheme, user));
        return user;
    }

    public async Task<bool> CheckAsync() => await UserAsync() is not null;
    public async Task<bool> GuestAsync() => !await CheckAsync();
    public async Task<string?> IdAsync(string claimType = ClaimTypes.NameIdentifier) =>
        (await UserAsync())?.FindFirst(claimType)?.Value;

    public async Task LoginAsync(ClaimsPrincipal principal, bool remember = false)
    {
        ArgumentNullException.ThrowIfNull(principal);
        await context.SignInAsync(scheme, principal, new AuthenticationProperties { IsPersistent = remember });
        SetCurrentUser(principal);
        events?.DispatchEvent(new AuthenticationLogin(scheme, principal, remember));
        events?.DispatchEvent(new AuthenticationAuthenticated(scheme, principal));
    }

    public async Task LogoutAsync()
    {
        var previous = await UserAsync();
        await context.SignOutAsync(scheme);
        user = null;
        resolved = true;
        context.User = new ClaimsPrincipal(new ClaimsIdentity());
        events?.DispatchEvent(new AuthenticationLogout(scheme, previous));
    }
}
