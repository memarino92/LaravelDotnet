using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed partial class AuthenticationGuard
{
    public Task<bool> AttemptWhenAsync(ICredentialProvider provider, IReadOnlyDictionary<string, object?> credentials,
        Func<ClaimsPrincipal, AuthenticationGuard, bool>? condition = null, bool remember = false,
        CancellationToken cancellationToken = default) =>
        AttemptWhenAllAsync(provider, credentials, condition is null ? null : [condition], remember, cancellationToken);

    public Task<bool> AttemptWhenAsync(ICredentialProvider provider, IReadOnlyDictionary<string, object?> credentials,
        Func<ClaimsPrincipal, AuthenticationGuard, CancellationToken, Task<bool>> condition, bool remember = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return AttemptCoreAsync(provider, credentials, [condition], remember, cancellationToken);
    }

    public Task<bool> AttemptWhenAllAsync(ICredentialProvider provider, IReadOnlyDictionary<string, object?> credentials,
        IEnumerable<Func<ClaimsPrincipal, AuthenticationGuard, bool>>? conditions = null, bool remember = false,
        CancellationToken cancellationToken = default) =>
        AttemptCoreAsync(provider, credentials, conditions?.Select(condition =>
        {
            ArgumentNullException.ThrowIfNull(condition);
            return (Func<ClaimsPrincipal, AuthenticationGuard, CancellationToken, Task<bool>>)
                ((principal, guard, _) => Task.FromResult(condition(principal, guard)));
        }), remember, cancellationToken);

    public Task<bool> AttemptWhenAllAsync(ICredentialProvider provider, IReadOnlyDictionary<string, object?> credentials,
        IEnumerable<Func<ClaimsPrincipal, AuthenticationGuard, CancellationToken, Task<bool>>> conditions,
        bool remember = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        return AttemptCoreAsync(provider, credentials, conditions, remember, cancellationToken);
    }
}
