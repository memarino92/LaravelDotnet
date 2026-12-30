using System.Security.Claims;
using LaravelDotnet.Events;
using Microsoft.AspNetCore.Identity;

namespace LaravelDotnet.Auth;

public sealed record EmailVerified<TUser>(TUser User) where TUser : class;

public sealed class IdentityEmailVerification<TUser> where TUser : class
{
    private readonly UserManager<TUser> users;
    private readonly EventDispatcher? events;

    public IdentityEmailVerification(UserManager<TUser> users, EventDispatcher? events = null)
    {
        ArgumentNullException.ThrowIfNull(users);
        if (!users.SupportsUserEmail) throw new NotSupportedException("Email verification requires an Identity email store.");
        this.users = users;
        this.events = events;
    }

    public async Task<IdentityResult> SendVerificationAsync(ClaimsPrincipal principal,
        Func<TUser, string, CancellationToken, Task> deliver, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(deliver);
        cancellationToken.ThrowIfCancellationRequested();
        if (principal.Identity?.IsAuthenticated != true) return InvalidUser();
        var user = await users.GetUserAsync(principal);
        cancellationToken.ThrowIfCancellationRequested();
        if (user is null) return InvalidUser();
        var confirmed = await users.IsEmailConfirmedAsync(user);
        cancellationToken.ThrowIfCancellationRequested();
        if (confirmed) return IdentityResult.Success;
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        cancellationToken.ThrowIfCancellationRequested();
        await deliver(user, token, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return IdentityResult.Success;
    }

    public async Task<IdentityResult> VerifyAsync(ClaimsPrincipal principal, string token,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(token);
        cancellationToken.ThrowIfCancellationRequested();
        if (principal.Identity?.IsAuthenticated != true) return InvalidUser();
        var user = await users.GetUserAsync(principal);
        cancellationToken.ThrowIfCancellationRequested();
        if (user is null) return InvalidUser();
        var confirmed = await users.IsEmailConfirmedAsync(user);
        cancellationToken.ThrowIfCancellationRequested();
        if (confirmed) return IdentityResult.Success;
        var result = await users.ConfirmEmailAsync(user, token);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.Succeeded) events?.DispatchEvent(new EmailVerified<TUser>(user));
        return result;
    }

    private static IdentityResult InvalidUser() => IdentityResult.Failed(new IdentityError
    {
        Code = "InvalidUser", Description = "An authenticated Identity user was not found."
    });
}
