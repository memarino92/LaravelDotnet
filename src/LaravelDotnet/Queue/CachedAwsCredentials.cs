using Amazon.Runtime;

namespace LaravelDotnet.Queue;

/// <summary>AWS SDK credentials supplied by the shared credential-cache policy.</summary>
public sealed class CachedAwsCredentials(AwsCredentialCache cache, string key, Func<CancellationToken, Task<AwsCredentialSet>> provider) : AWSCredentials
{
    private readonly AwsCredentialCache cache = cache ?? throw new ArgumentNullException(nameof(cache));
    private readonly string key = key ?? throw new ArgumentNullException(nameof(key));
    private readonly Func<CancellationToken, Task<AwsCredentialSet>> provider = provider ?? throw new ArgumentNullException(nameof(provider));
    public override ImmutableCredentials GetCredentials() => SqsQueue.Sync(GetCredentialsAsync);
    public override Task<ImmutableCredentials> GetCredentialsAsync() => GetCredentialsAsync(CancellationToken.None);
    public async Task<ImmutableCredentials> GetCredentialsAsync(CancellationToken cancellationToken)
    {
        var resolved = await cache.ResolveAsync(key, provider, cancellationToken).ConfigureAwait(false);
        Expiration = resolved.ExpiresAt?.UtcDateTime; return resolved.ToSdkCredentials();
    }
}
