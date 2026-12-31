using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class FileValidator
{
    public ValueTask<MessageBag> ValidateAsync(IReadOnlyDictionary<string, object?> input, CancellationToken cancellationToken = default)
    { ArgumentNullException.ThrowIfNull(input); return validator.ValidateFilesAsync(input, cancellationToken: cancellationToken); }

    public ValueTask<MessageBag> ValidateAsync(IReadOnlyDictionary<string, object?> input, IPresenceVerifier verifier, CancellationToken cancellationToken = default)
    { ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(verifier); return validator.ValidateFilesAsync(input, verifier, cancellationToken: cancellationToken); }

    internal ValueTask<MessageBag> ValidateAsync(IReadOnlyDictionary<string, object?> input, Func<IPresenceVerifier?> resolvePresence, CancellationToken cancellationToken, Func<ICurrentPasswordVerifier?>? resolveCurrentPassword = null) =>
        validator.ValidateFilesAsync(input, resolvePresence: resolvePresence, cancellationToken: cancellationToken, resolveCurrentPassword: resolveCurrentPassword);

    public ValueTask<Dictionary<string, object?>> ValidatedAsync(IReadOnlyDictionary<string, object?> input, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default)
    { ArgumentNullException.ThrowIfNull(input); return validator.ValidatedFilesAsync(input, excludeUnvalidatedArrayKeys, cancellationToken: cancellationToken); }

    public ValueTask<Dictionary<string, object?>> ValidatedAsync(IReadOnlyDictionary<string, object?> input, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default)
    { ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(verifier); return validator.ValidatedFilesAsync(input, excludeUnvalidatedArrayKeys, verifier, cancellationToken); }

    public async ValueTask<ValidatedInput> SafeAsync(IReadOnlyDictionary<string, object?> input, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default) =>
        new(await ValidatedAsync(input, excludeUnvalidatedArrayKeys, cancellationToken).ConfigureAwait(false));

    public async ValueTask<ValidatedInput> SafeAsync(IReadOnlyDictionary<string, object?> input, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default) =>
        new(await ValidatedAsync(input, verifier, excludeUnvalidatedArrayKeys, cancellationToken).ConfigureAwait(false));

    public async ValueTask<Dictionary<string, object?>> SafeAsync(IReadOnlyDictionary<string, object?> input, string[] keys, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default) =>
        (await SafeAsync(input, excludeUnvalidatedArrayKeys, cancellationToken).ConfigureAwait(false)).Only(keys);

    public async ValueTask<Dictionary<string, object?>> SafeAsync(IReadOnlyDictionary<string, object?> input, string[] keys, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default) =>
        (await SafeAsync(input, verifier, excludeUnvalidatedArrayKeys, cancellationToken).ConfigureAwait(false)).Only(keys);

    public async ValueTask ValidateOrThrowAsync(IReadOnlyDictionary<string, object?> input, CancellationToken cancellationToken = default)
    {
        var errors = await ValidateAsync(input, cancellationToken).ConfigureAwait(false);
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    public async ValueTask ValidateOrThrowAsync(IReadOnlyDictionary<string, object?> input, IPresenceVerifier verifier, CancellationToken cancellationToken = default)
    {
        var errors = await ValidateAsync(input, verifier, cancellationToken).ConfigureAwait(false);
        if (errors.Count > 0) throw new ValidationException(errors);
    }
}
