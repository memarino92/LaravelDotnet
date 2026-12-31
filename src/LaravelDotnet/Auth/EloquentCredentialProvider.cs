using System.Data.Common;
using System.Security.Claims;
using LaravelDotnet.Database.Eloquent;
using Microsoft.AspNetCore.Identity;

namespace LaravelDotnet.Auth;

public sealed partial class EloquentCredentialProvider<T>(DbConnection connection, IPasswordHasher<T> passwordHasher,
    Func<T, ClaimsPrincipal> principalFactory, string passwordColumn = "password", DbTransaction? transaction = null,
    string? identifierColumn = null) : ICredentialProvider, IUserIdentifierProvider, IUserTokenProvider, IUserPasswordVerifier
    where T : Model, new()
{
    public LaravelDotnet.Events.EventDispatcher? EventDispatcher { get; set; }
    public Action<ModelQuery<T>>? QueryCallback { get; set; }

    public Task<ClaimsPrincipal?> RetrieveByTokenAsync(string storageKey, string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(storageKey);
        ArgumentNullException.ThrowIfNull(token);
        cancellationToken.ThrowIfCancellationRequested();
        var query = NewQuery();
        cancellationToken.ThrowIfCancellationRequested();
        var model = query.Where(storageKey, token).First();
        cancellationToken.ThrowIfCancellationRequested();
        var principal = model is null ? null : principalFactory(model);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(principal);
    }

    public Task<ClaimsPrincipal?> RetrieveByIdAsync(object identifier, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        cancellationToken.ThrowIfCancellationRequested();
        var query = NewQuery();
        cancellationToken.ThrowIfCancellationRequested();
        var model = query.Where(identifierColumn ?? new T().KeyName, identifier).First();
        cancellationToken.ThrowIfCancellationRequested();
        var principal = model is null ? null : principalFactory(model);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(principal);
    }

    private ModelQuery<T> NewQuery()
    {
        var query = Model.Query<T>(connection, transaction);
        query.EventDispatcher = EventDispatcher;
        QueryCallback?.Invoke(query);
        return query;
    }

    public async Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default) => (await ValidateCredentialsAsync(credentials, cancellationToken))?.Principal;

    public Task<CredentialValidationResult?> ValidateCredentialsAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();
        if (credentials.GetValueOrDefault("password") is not string password)
            return Task.FromResult<CredentialValidationResult?>(null);
        var lookup = credentials.Where(pair => !pair.Key.Contains("password", StringComparison.Ordinal)).ToArray();
        if (lookup.Length == 0) return Task.FromResult<CredentialValidationResult?>(null);
        var query = NewQuery();
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var (key, value) in lookup)
        {
            switch (value)
            {
                case Action<ModelQuery<T>> callback:
                    callback(query);
                    break;
                case System.Collections.IDictionary dictionary:
                    query.QueryBuilder.WhereIn(key, dictionary.Values.Cast<object?>());
                    break;
                case System.Collections.IEnumerable values when value is not string and not byte[]:
                    query.QueryBuilder.WhereIn(key, values.Cast<object?>());
                    break;
                default:
                    query.Where(key, value);
                    break;
            }
            cancellationToken.ThrowIfCancellationRequested();
        }
        var model = query.First();
        cancellationToken.ThrowIfCancellationRequested();
        if (model?.GetAttributes().GetValueOrDefault(passwordColumn) is not string hash)
            return Task.FromResult<CredentialValidationResult?>(null);
        PasswordVerificationResult result;
        try { result = passwordHasher.VerifyHashedPassword(model, hash, password); }
        catch (FormatException) { return Task.FromResult<CredentialValidationResult?>(null); }
        cancellationToken.ThrowIfCancellationRequested();
        if (result == PasswordVerificationResult.Failed) return Task.FromResult<CredentialValidationResult?>(null);
        var needsRehash = result == PasswordVerificationResult.SuccessRehashNeeded;
        return Task.FromResult<CredentialValidationResult?>(new(principalFactory(model), Rehash));

        Task Rehash(bool force, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!needsRehash && !force) return Task.CompletedTask;
            var hash = passwordHasher.HashPassword(model, password);
            token.ThrowIfCancellationRequested();
            model.ForceFill(new Dictionary<string, object?> { [passwordColumn] = hash });
            needsRehash = false;
            model.Save(connection, transaction);
            return Task.CompletedTask;
        }
    }
}
