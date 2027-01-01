using System.Security.Cryptography;
using System.Text;
using Amazon.Runtime;
using Amazon.Runtime.Credentials;
using Amazon.SQS;
using LaravelDotnet.Cache;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

public sealed class SqsCredentialOptions
{
    public AWSCredentials? Credentials { get; set; }
    public string? AccessKey { get; set; }
    public string? SecretKey { get; set; }
    public string? Token { get; set; }
    public string? Provider { get; set; }
    public string? Region { get; set; }
    public string? Prefix { get; set; }
    public string? Suffix { get; set; }
    public bool CacheEnabled { get; set; }
    public string? Store { get; set; }
    public string? FallbackStore { get; set; }
}

/// <summary>Configures SQS SDK credentials while retaining explicit providers and static credentials.</summary>
public sealed class SqsConnector(Func<string?, IAwsCredentialStore> stores,
    Func<string?, CancellationToken, Task<AWSCredentials>>? credentialProvider = null, TimeProvider? clock = null)
{
    private readonly Func<string?, IAwsCredentialStore> stores = stores ?? throw new ArgumentNullException(nameof(stores));
    public static SqsConnector ForRepositories(Func<string?, CacheRepository> repositories,
        Func<string?, CancellationToken, Task<AWSCredentials>>? credentialProvider = null, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(repositories); return new(name => new RepositoryAwsCredentialStore(repositories(name)), credentialProvider, clock);
    }
    public AWSCredentials? ResolveCredentials(SqsCredentialOptions options, IClientConfig? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Credentials is not null and not AnonymousAWSCredentials) return options.Credentials;
        if (Arr.Truthy(options.AccessKey) && Arr.Truthy(options.SecretKey)) return Arr.Truthy(options.Token)
            ? new SessionAWSCredentials(options.AccessKey, options.SecretKey, options.Token)
            : new BasicAWSCredentials(options.AccessKey, options.SecretKey);
        if (options.Credentials is not null) return options.Credentials;
        if (options.Provider is not null && options.Provider is not ("ecs" or "instance")) throw new ArgumentException($"Invalid credential provider [{options.Provider}].", nameof(options));
        if (options.Provider is null && !options.CacheEnabled) return null;
        var provider = new DeferredProvider(options.Provider, credentialProvider ?? ((name, cancellationToken) => DefaultProviderAsync(name, configuration, cancellationToken)));
        if (!options.CacheEnabled) return provider;
        var primary = options.Store; var fallback = options.FallbackStore;
        var cache = AwsCredentialCache.UsingStores(() => stores(primary), Arr.Truthy(fallback) ? () => stores(fallback) : null, clock);
        return new CachedAwsCredentials(cache, CredentialsCacheKey(options, region: configuration?.RegionEndpoint?.SystemName ?? configuration?.AuthenticationRegion), provider.GetSnapshotAsync);
    }
    /// <summary>Creates a client owned by the caller; it can be supplied to AddLaravelSqsQueue.</summary>
    public AmazonSQSClient CreateClient(AmazonSQSConfig configuration, SqsCredentialOptions options)
    {
        ArgumentNullException.ThrowIfNull(configuration); var credentials = ResolveCredentials(options, configuration);
        return credentials is null ? new AmazonSQSClient(configuration) : new AmazonSQSClient(credentials, configuration);
    }
    public static string CredentialsCacheKey(SqsCredentialOptions options, Func<string, string?>? environment = null, string? region = null)
    {
        ArgumentNullException.ThrowIfNull(options); environment ??= Environment.GetEnvironmentVariable;
        var identity = string.Join('|', environment("AWS_CONTAINER_CREDENTIALS_FULL_URI") ?? "", environment("AWS_CONTAINER_AUTHORIZATION_TOKEN_FILE") ?? "", options.Provider ?? "", options.Region ?? region ?? "", options.Prefix ?? "", options.Suffix ?? "");
        return "aws:sqs:credentials:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }
    private static async Task<AWSCredentials> DefaultProviderAsync(string? name, IClientConfig? configuration, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return name switch
        {
            "ecs" => new GenericContainerCredentials(), "instance" => new InstanceProfileAWSCredentials(),
            _ => await DefaultAWSCredentialsIdentityResolver.GetCredentialsAsync(configuration).WaitAsync(cancellationToken).ConfigureAwait(false),
        };
    }
    private sealed class DeferredProvider(string? name, Func<string?, CancellationToken, Task<AWSCredentials>> factory) : AWSCredentials
    {
        private readonly SemaphoreSlim gate = new(1, 1);
        private AWSCredentials? source;
        internal async Task<AwsCredentialSet> GetSnapshotAsync(CancellationToken cancellationToken)
        {
            var current = Volatile.Read(ref source);
            if (current is null)
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try { current = source ??= await factory(name, cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("The SDK credential resolver returned null."); }
                finally { gate.Release(); }
            }
            var credentials = await current.GetCredentialsAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
            return new(credentials.AccessKey, credentials.SecretKey, credentials.Token, current.Expiration is { } expiration ? new DateTimeOffset(expiration.ToUniversalTime()) : null, credentials.AccountId);
        }
        public override ImmutableCredentials GetCredentials() => SqsQueue.Sync(() => GetCredentialsAsync());
        public override async Task<ImmutableCredentials> GetCredentialsAsync()
        { var snapshot = await GetSnapshotAsync(CancellationToken.None).ConfigureAwait(false); Expiration = snapshot.ExpiresAt?.UtcDateTime; return snapshot.ToSdkCredentials(); }
    }
}
