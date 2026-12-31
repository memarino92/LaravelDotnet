using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace LaravelDotnet.Auth;

public sealed partial class IdentityCredentialProvider<TUser> : ICredentialProvider, IUserIdentifierProvider, IUserPasswordVerifier where TUser : class
{
    private readonly UserManager<TUser> users;
    private readonly IUserClaimsPrincipalFactory<TUser> principals;
    private readonly IUserPasswordStore<TUser> passwords;
    public string LoginKey { get; }
    public bool UseEmail { get; }
    public Func<TUser, IReadOnlyDictionary<string, object?>, CancellationToken, Task<bool>>? AdditionalCredentials { get; set; }

    public IdentityCredentialProvider(UserManager<TUser> users, IUserClaimsPrincipalFactory<TUser> principals,
        IUserStore<TUser> store, string loginKey = "email", bool useEmail = true)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(principals);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrEmpty(loginKey);
        this.users = users;
        this.principals = principals;
        passwords = store as IUserPasswordStore<TUser> ?? throw new NotSupportedException("The Identity store must support passwords.");
        LoginKey = loginKey;
        UseEmail = useEmail;
    }

    public async Task<ClaimsPrincipal?> RetrieveByIdAsync(object identifier, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        cancellationToken.ThrowIfCancellationRequested();
        var id = Convert.ToString(identifier, CultureInfo.InvariantCulture);
        if (string.IsNullOrEmpty(id)) return null;
        var user = await users.FindByIdAsync(id);
        cancellationToken.ThrowIfCancellationRequested();
        if (user is null) return null;
        var principal = await principals.CreateAsync(user);
        cancellationToken.ThrowIfCancellationRequested();
        return principal;
    }

    public async Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default) => (await ValidateCredentialsAsync(credentials, cancellationToken))?.Principal;

    public async Task<CredentialValidationResult?> ValidateCredentialsAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();
        if (credentials.GetValueOrDefault(LoginKey) is not string login || string.IsNullOrEmpty(login)
            || credentials.GetValueOrDefault("password") is not string password) return null;
        var extra = new System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(credentials
            .Where(pair => pair.Key != LoginKey && !pair.Key.Contains("password", StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value));
        var additional = AdditionalCredentials;
        if (extra.Count > 0 && additional is null) return null;
        var user = UseEmail ? await users.FindByEmailAsync(login) : await users.FindByNameAsync(login);
        cancellationToken.ThrowIfCancellationRequested();
        if (user is null) return null;
        if (additional is not null)
        {
            var allowed = await additional(user, extra, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!allowed) return null;
        }
        var hash = await passwords.GetPasswordHashAsync(user, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (hash is null) return null;
        PasswordVerificationResult verification;
        try { verification = users.PasswordHasher.VerifyHashedPassword(user, hash, password); }
        catch (FormatException) { return null; }
        cancellationToken.ThrowIfCancellationRequested();
        if (verification == PasswordVerificationResult.Failed) return null;
        var principal = await principals.CreateAsync(user);
        cancellationToken.ThrowIfCancellationRequested();
        var needsRehash = verification == PasswordVerificationResult.SuccessRehashNeeded;
        CredentialValidationResult validation = null!;
        validation = new CredentialValidationResult(principal, async (force, token) =>
        {
            token.ThrowIfCancellationRequested();
            if (!needsRehash && !force) return;
            var replacement = users.PasswordHasher.HashPassword(user, password);
            token.ThrowIfCancellationRequested();
            await passwords.SetPasswordHashAsync(user, replacement, token);
            token.ThrowIfCancellationRequested();
            var result = users.SupportsUserSecurityStamp ? await users.UpdateSecurityStampAsync(user) : await users.UpdateAsync(user);
            token.ThrowIfCancellationRequested();
            if (!result.Succeeded)
                throw new InvalidOperationException("Identity password update failed: " + string.Join(", ", result.Errors.Select(error => error.Code)));
            validation.Principal = await principals.CreateAsync(user);
            token.ThrowIfCancellationRequested();
            needsRehash = false;
        });
        return validation;
    }
}
