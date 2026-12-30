using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Events;
using Microsoft.AspNetCore.Identity;

namespace LaravelDotnet.Auth;

public static class PasswordBrokerStatus
{
    public const string ResetLinkSent = "passwords.sent";
    public const string PasswordReset = "passwords.reset";
    public const string InvalidUser = "passwords.user";
    public const string InvalidToken = "passwords.token";
    public const string ResetThrottled = "passwords.throttled";
    public const string ResetFailed = "passwords.failed";
}

public sealed record PasswordResetResult(string Status, IReadOnlyList<IdentityError> Errors);
public sealed record PasswordReset<TUser>(TUser User) where TUser : class;
public sealed record PasswordResetLinkSent<TUser>(TUser User) where TUser : class;

public sealed class IdentityPasswordBroker<TUser> where TUser : class
{
    private const string StorageProvider = "LaravelDotnet.PasswordReset";
    private readonly UserManager<TUser> users;
    private readonly TimeProvider clock;
    private readonly EventDispatcher? events;
    private sealed record TokenRecord(byte[] Digest, long CreatedAt);
    public TimeSpan Throttle { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan Lifetime { get; init; } = TimeSpan.FromHours(1);
    public string Name { get; init; } = "default";

    public IdentityPasswordBroker(UserManager<TUser> users, TimeProvider? clock = null, EventDispatcher? events = null)
    {
        ArgumentNullException.ThrowIfNull(users);
        if (!users.SupportsUserPassword || !users.SupportsUserEmail || !users.SupportsUserSecurityStamp || !users.SupportsUserAuthenticationTokens)
            throw new NotSupportedException("Password reset requires an Identity store supporting passwords, email, security stamps and authentication tokens.");
        this.users = users;
        this.clock = clock ?? TimeProvider.System;
        this.events = events;
    }

    public async Task<string> SendResetLinkAsync(string email, Func<TUser, string, CancellationToken, Task> deliver,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deliver);
        ValidateConfiguration();
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(email)) return PasswordBrokerStatus.InvalidUser;
        var user = await users.FindByEmailAsync(email);
        cancellationToken.ThrowIfCancellationRequested();
        if (user is null) return PasswordBrokerStatus.InvalidUser;
        var previous = await ReadToken(user);
        cancellationToken.ThrowIfCancellationRequested();
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        if (previous is not null && now - (double)previous.CreatedAt < Throttle.TotalSeconds)
            return PasswordBrokerStatus.ResetThrottled;
        var token = await users.GeneratePasswordResetTokenAsync(user);
        cancellationToken.ThrowIfCancellationRequested();
        var record = new TokenRecord(SHA256.HashData(Encoding.UTF8.GetBytes(token)), now);
        EnsureSaved(await users.SetAuthenticationTokenAsync(user, StorageProvider, Name, JsonSerializer.Serialize(record)));
        cancellationToken.ThrowIfCancellationRequested();
        await deliver(user, token, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        events?.DispatchEvent(new PasswordResetLinkSent<TUser>(user));
        return PasswordBrokerStatus.ResetLinkSent;
    }

    public async Task<PasswordResetResult> ResetAsync(string email, string token, string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(password);
        ValidateConfiguration();
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(email)) return Result(PasswordBrokerStatus.InvalidUser);
        var user = await users.FindByEmailAsync(email);
        cancellationToken.ThrowIfCancellationRequested();
        if (user is null) return Result(PasswordBrokerStatus.InvalidUser);
        if (string.IsNullOrEmpty(token)) return Result(PasswordBrokerStatus.InvalidToken);
        var record = await ReadToken(user);
        cancellationToken.ThrowIfCancellationRequested();
        if (record is null || clock.GetUtcNow().ToUnixTimeSeconds() - (double)record.CreatedAt > Lifetime.TotalSeconds
            || !CryptographicOperations.FixedTimeEquals(record.Digest, SHA256.HashData(Encoding.UTF8.GetBytes(token))))
            return Result(PasswordBrokerStatus.InvalidToken);
        var reset = await users.ResetPasswordAsync(user, token, password);
        cancellationToken.ThrowIfCancellationRequested();
        if (!reset.Succeeded)
            return new PasswordResetResult(reset.Errors.Any(error => error.Code == users.ErrorDescriber.InvalidToken().Code)
                ? PasswordBrokerStatus.InvalidToken : PasswordBrokerStatus.ResetFailed, Array.AsReadOnly(reset.Errors.ToArray()));
        EnsureSaved(await users.RemoveAuthenticationTokenAsync(user, StorageProvider, Name));
        cancellationToken.ThrowIfCancellationRequested();
        events?.DispatchEvent(new PasswordReset<TUser>(user));
        return Result(PasswordBrokerStatus.PasswordReset);
    }

    private async Task<TokenRecord?> ReadToken(TUser user)
    {
        var value = await users.GetAuthenticationTokenAsync(user, StorageProvider, Name);
        if (value is null) return null;
        try { return JsonSerializer.Deserialize<TokenRecord>(value) is { Digest.Length: 32 } record ? record : null; }
        catch (JsonException) { return null; }
    }

    private void ValidateConfiguration()
    {
        ArgumentException.ThrowIfNullOrEmpty(Name);
        if (Throttle < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(Throttle));
        if (Lifetime <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(Lifetime));
    }

    private static PasswordResetResult Result(string status) => new(status, Array.Empty<IdentityError>());
    private static void EnsureSaved(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException("Identity reset-token update failed: " + string.Join(", ", result.Errors.Select(error => error.Code)));
    }
}
