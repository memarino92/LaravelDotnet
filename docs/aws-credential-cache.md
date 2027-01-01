# AWS credential caching

`AwsCredentialCache` shares credential results through a primary store and an optional fallback store. It follows Laravel's refresh window, lock timing and cache-failure policy, and can supply the AWS .NET SDK through `CachedAwsCredentials`. `SqsConnector` selects explicit, static, named or default SDK providers without replacing the existing application-owned client workflow.

```csharp
services.AddSingleton<IAmazonSQS>(provider =>
{
    var stores = provider.GetRequiredService<CacheStoreRegistry>();
    var connector = SqsConnector.ForRepositories(name => stores.Store(name));
    return connector.CreateClient(
        new AmazonSQSConfig { RegionEndpoint = RegionEndpoint.USEast1 },
        new SqsCredentialOptions { CacheEnabled = true, Region = "us-east-1" });
});
services.AddLaravelSqsQueue(provider => provider.GetRequiredService<IAmazonSQS>(), codecFactory);
```

The service provider owns the registered client and disposes it at its normal lifetime boundary. `CreateClient` returns a caller-owned SDK client. `ResolveCredentials` can be used independently with any AWS client; a null result leaves default credential selection to the SDK. Explicit `AWSCredentials` instances remain unchanged. `AnonymousAWSCredentials` represents native anonymous/false configuration. `AccessKey` and `SecretKey` create static credentials, with `Token` selecting session credentials. Named `Provider` values are `ecs` and `instance`; other names throw. Provider selection and fetching remain lazy. SDK client configuration participates in default-provider selection and supplies the region for cache scoping when the options omit it.

`SqsCredentialOptions` also accepts `Store` and `FallbackStore`, plus `Region`, `Prefix` and `Suffix` for cache identity. The native-compatible `aws:sqs:credentials:` key includes the container credential URI, authorization-token filename, provider name and connection dimensions. `CredentialsCacheKey` accepts an environment lookup for deterministic configuration. It does not fetch credentials or read a token file.

## Refresh and fallback behavior

Cached results are fresh only when they have no expiry or expire strictly more than 60 seconds from the current clock. Refresh results are stored until 60 seconds before their expiry; results already inside that window remove stale entries. Credentials without an expiry are stored without a TTL. Expiration is captured after the SDK provider fetch, together with the access key, secret, token and optional account ID belonging to that fetch.

Fresh primary data wins over fallback data. Successful fetches write through to both stores so a fallback is already warm if the primary becomes unavailable. Ordinary cache read, write and lock failures behave like misses; provider exceptions propagate unchanged. Cancellation propagates and refresh leases release in a finalizer. SDK APIs without cancellation support may continue their underlying operation after the caller stops waiting.

When a store supports refresh locking, resolution obtains a 15-second owner lease, waits up to five seconds, then checks both stores again before fetching. This permits reuse of credentials refreshed by another caller. Releasing an expired lease cannot remove a newer owner's lease when the backend honors the lock contract.

## Store adapters

`new AwsCredentialCache(() => primary, () => fallback, clock)` adapts existing `CacheRepository` instances. Their array stores and refresh leases are local to the application process. Sharing a repository across scopes shares its cache; creating separate array stores in other processes does not.

`AwsCredentialCache.UsingStores` accepts `IAwsCredentialStore` factories. `DistributedAwsCredentialStore` implements that contract over an application-owned `IDistributedCache` and serializes `AwsCredentialSet` values. A shared backend can therefore share results between application instances. A memory implementation remains process-local. The selected cache stores the access key, secret, session token, expiry and optional account ID.

`IDistributedCache` has no lock operation, so that adapter does not claim refresh coordination. A backend that also implements `IAwsCredentialRefreshLockStore` can supply an owner-aware `IAsyncDisposable` lease. Without that capability, cached values still share normally, but simultaneous misses can invoke multiple fetches. Both store factories can fail independently without preventing a direct credential fetch.

## AWS SDK and verification

`CachedAwsCredentials` implements the SDK's [AWSCredentials API](https://docs.aws.amazon.com/sdkfornet/v4/apidocs/items/Runtime/TAWSCredentials.html), including synchronous and asynchronous retrieval. It updates the SDK expiration after resolution and preserves session tokens and account IDs. The synchronous facade restores the caller's synchronization context. Credential selection and network access remain delegated to the SDK or an explicitly supplied provider factory.

The pinned `aws-credential-cache` fixture runs all 15 original `QueueSqsConnectorTest` methods unchanged against production native cache, lock, connector and credential classes. Its providers use fake credential values and make no AWS calls. Additional native vectors verify cache identity keys. CLR checks add expiry boundaries, permanent credentials, concurrent refresh, provider failure recovery, cancellation, distributed serialization, lazy SDK provider selection and real SDK request signing through an isolated HTTP handler. The package consumer verifies credential-cache use through the built package. The native test named for another process verifies repeated cache reuse; neither that array-store test nor the memory distributed-cache test establishes multi-process backend behavior.
