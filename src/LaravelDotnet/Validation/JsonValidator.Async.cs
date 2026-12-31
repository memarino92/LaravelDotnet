using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    public async ValueTask<MessageBag> ValidateAsync(JsonElement input, CancellationToken cancellationToken = default) =>
        (await RunValidationCore(input, cancellationToken: cancellationToken).ConfigureAwait(false)).Errors;

    public async ValueTask<MessageBag> ValidateAsync(JsonElement input, IPresenceVerifier verifier, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        return (await RunValidationCore(input, verifier, cancellationToken: cancellationToken).ConfigureAwait(false)).Errors;
    }

    internal async ValueTask<MessageBag> ValidateAsync(JsonElement input, Func<IPresenceVerifier?> resolvePresence, CancellationToken cancellationToken, Func<ICurrentPasswordVerifier?>? resolveCurrentPassword = null) =>
        (await RunValidationCore(input, resolvePresence: resolvePresence, cancellationToken: cancellationToken, resolveCurrentPassword: resolveCurrentPassword).ConfigureAwait(false)).Errors;

    public async ValueTask<Dictionary<string, object?>> ValidatedAsync(JsonElement input, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default) =>
        ExtractValidated(await RunValidationCore(input, cancellationToken: cancellationToken).ConfigureAwait(false), excludeUnvalidatedArrayKeys);

    public async ValueTask<Dictionary<string, object?>> ValidatedAsync(JsonElement input, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        return ExtractValidated(await RunValidationCore(input, verifier, cancellationToken: cancellationToken).ConfigureAwait(false), excludeUnvalidatedArrayKeys);
    }

    public async ValueTask<ValidatedInput> SafeAsync(JsonElement input, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default) =>
        new(await ValidatedAsync(input, excludeUnvalidatedArrayKeys, cancellationToken).ConfigureAwait(false));

    public async ValueTask<ValidatedInput> SafeAsync(JsonElement input, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default) =>
        new(await ValidatedAsync(input, verifier, excludeUnvalidatedArrayKeys, cancellationToken).ConfigureAwait(false));

    public async ValueTask<Dictionary<string, object?>> SafeAsync(JsonElement input, string[] keys, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default) =>
        (await SafeAsync(input, excludeUnvalidatedArrayKeys, cancellationToken).ConfigureAwait(false)).Only(keys);

    public async ValueTask<Dictionary<string, object?>> SafeAsync(JsonElement input, string[] keys, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false, CancellationToken cancellationToken = default) =>
        (await SafeAsync(input, verifier, excludeUnvalidatedArrayKeys, cancellationToken).ConfigureAwait(false)).Only(keys);

    public async ValueTask ValidateOrThrowAsync(JsonElement input, CancellationToken cancellationToken = default)
    {
        var errors = await ValidateAsync(input, cancellationToken).ConfigureAwait(false);
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    public async ValueTask ValidateOrThrowAsync(JsonElement input, IPresenceVerifier verifier, CancellationToken cancellationToken = default)
    {
        var errors = await ValidateAsync(input, verifier, cancellationToken).ConfigureAwait(false);
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    internal async ValueTask<MessageBag> ValidateFilesAsync(IReadOnlyDictionary<string, object?> input, IPresenceVerifier? verifier = null,
        Func<IPresenceVerifier?>? resolvePresence = null, CancellationToken cancellationToken = default, Func<ICurrentPasswordVerifier?>? resolveCurrentPassword = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var projection = JsonSerializer.SerializeToElement(input, FileProjectionOptions);
        return (await RunValidationCore(projection, verifier, resolvePresence, nativeInput: input, cancellationToken: cancellationToken, resolveCurrentPassword: resolveCurrentPassword).ConfigureAwait(false)).Errors;
    }

    internal async ValueTask<Dictionary<string, object?>> ValidatedFilesAsync(IReadOnlyDictionary<string, object?> input, bool excludeUnvalidatedArrayKeys,
        IPresenceVerifier? verifier = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var projection = JsonSerializer.SerializeToElement(input, FileProjectionOptions);
        return ExtractNativeValidated(await RunValidationCore(projection, verifier, nativeInput: input, cancellationToken: cancellationToken).ConfigureAwait(false), excludeUnvalidatedArrayKeys);
    }
}
