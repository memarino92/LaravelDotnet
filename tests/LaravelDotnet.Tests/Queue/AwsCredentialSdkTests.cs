using Amazon.Runtime;
using Amazon.SQS;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class AwsCredentialSdkTests
{
    [Fact]
    public async Task ConnectorCapturesFetchedExpirationAndTheSdkSignsWithCachedSessionCredentials()
    {
        var repository = new CacheRepository(new ArrayCacheStore()); var source = new Provider(); var resolutions = 0;
        var connector = SqsConnector.ForRepositories(_ => repository, (_, _) => { resolutions++; return Task.FromResult<AWSCredentials>(source); });
        var options = new SqsCredentialOptions { CacheEnabled = true, Prefix = "prefix" };
        var credentials = Assert.IsType<CachedAwsCredentials>(connector.ResolveCredentials(options, new AmazonSQSConfig { AuthenticationRegion = "us-east-1" })); Assert.Equal(0, resolutions);
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler, credentials);
        handler.InspectRequest = request => { Assert.Contains("Credential=cached-key/", request.Headers.GetValues("Authorization").Single()); Assert.Equal("cached-token", request.Headers.GetValues("X-Amz-Security-Token").Single()); };
        handler.Replies.Enqueue("{\"Attributes\":{}}"); handler.Replies.Enqueue("{\"Attributes\":{}}"); var queue = new SqsQueue(client, "https://sqs.us-east-1.amazonaws.com/123/emails");
        Assert.Equal(0, await queue.SizeAsync()); Assert.Equal(0, await queue.SizeAsync()); Assert.Equal(1, source.Calls); Assert.Equal(1, resolutions);
        Assert.Equal(source.Expiration, credentials.Expiration); var saved = Assert.IsType<AwsCredentialSet>(repository.Get(SqsConnector.CredentialsCacheKey(options, region: "us-east-1")));
        Assert.Equal("123456789012", saved.AccountId); Assert.Equal("cached-token", saved.Token); Assert.Empty(handler.Replies);
    }
    [Fact]
    public async Task ExplicitSourcesStayUntouchedAndNamedProviderResolutionRemainsLazy()
    {
        var source = new Provider(); string? selected = null;
        var connector = new SqsConnector(_ => throw new InvalidOperationException("Caching is disabled."), (name, _) => { selected = name; return Task.FromResult<AWSCredentials>(source); });
        Assert.Same(source, connector.ResolveCredentials(new SqsCredentialOptions { Credentials = source, CacheEnabled = true })); Assert.Equal(0, source.Calls);
        var session = Assert.IsType<SessionAWSCredentials>(connector.ResolveCredentials(new SqsCredentialOptions { AccessKey = "key", SecretKey = "secret", Token = "token", CacheEnabled = true })); Assert.Equal("token", session.GetCredentials().Token);
        var named = connector.ResolveCredentials(new SqsCredentialOptions { Provider = "ecs" }); Assert.NotNull(named); Assert.Null(selected); Assert.Equal("cached-key", (await named.GetCredentialsAsync()).AccessKey); Assert.Equal("ecs", selected);
        Assert.Throws<ArgumentException>(() => connector.ResolveCredentials(new SqsCredentialOptions { Provider = "unsupported" }));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SynchronousSdkFacadeRestoresTheCallerContextOnSuccessAndFailure(bool fail)
    {
        var repository = new CacheRepository(new ArrayCacheStore()); var original = new InvalidOperationException("provider failed");
        var credentials = new CachedAwsCredentials(new AwsCredentialCache(() => repository), "key", async _ => { await Task.Yield(); if (fail) throw original; return new AwsCredentialSet("key", "secret"); });
        var previous = SynchronizationContext.Current; var current = new RejectingContext();
        try { SynchronizationContext.SetSynchronizationContext(current); if (fail) Assert.Same(original, Assert.Throws<InvalidOperationException>(() => credentials.GetCredentials())); else Assert.Equal("key", credentials.GetCredentials().AccessKey); Assert.Same(current, SynchronizationContext.Current); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
    private sealed class Provider : AWSCredentials
    {
        public int Calls;
        public override ImmutableCredentials GetCredentials() => throw new InvalidOperationException("The async SDK provider path was expected.");
        public override async Task<ImmutableCredentials> GetCredentialsAsync() { await Task.Yield(); Calls++; Expiration = DateTime.UtcNow.AddHours(1); return new ImmutableCredentials("cached-key", "cached-secret", "cached-token", "123456789012"); }
    }
    private sealed class RejectingContext : SynchronizationContext { public override void Post(SendOrPostCallback callback, object? state) => throw new InvalidOperationException("The caller's synchronization context was captured."); }
}
