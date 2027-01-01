using System.Text.Json;
using System.Text.Json.Nodes;
using Amazon.Runtime;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class AwsCredentialCacheTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "aws-credential-cache.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task OriginalConnectorAndCacheAssertionsReplay(string source, string expected)
    {
        var clock = new Clock(); var primary = new CacheRepository(new ArrayCacheStore(clock)); var fallback = new CacheRepository(new ArrayCacheStore(clock));
        var connector = SqsConnector.ForRepositories(_ => primary, (_, _) => throw new InvalidOperationException("The default credential provider should not be fetched while configuring."), clock);
        var observed = new List<object?[]>(); var cache = new AwsCredentialCache(() => primary, clock: clock); var calls = 0;
        AwsCredentialSet Set(string key, int? lifetime = 3600, string? token = null) => new(key, key.Replace("key", "secret", StringComparison.Ordinal), token, lifetime is null ? null : clock.GetUtcNow().AddSeconds(lifetime.Value));
        Task<AwsCredentialSet> Unexpected() => throw new InvalidOperationException("The underlying provider should not be invoked on a cache hit.");
        Task<AwsCredentialSet> Fetch(string key, int? lifetime = 3600) { calls++; return Task.FromResult(Set(key, lifetime)); }
        switch (source)
        {
            case "testCredentialsAreWrappedWithASharedCacheProviderWhenCachingIsEnabled":
                Assert.IsType<CachedAwsCredentials>(connector.ResolveCredentials(new SqsCredentialOptions { CacheEnabled = true })); observed.Add(["instanceOf", "Closure"]); break;
            case "testCredentialsAreNotWrappedWhenCachingIsNotConfigured":
            case "testCredentialsAreNotWrappedWhenCachingIsDisabled":
                Assert.Null(connector.ResolveCredentials(new SqsCredentialOptions { CacheEnabled = false })); observed.Add(["arrayNotHasKey", "credentials"]); break;
            case "testExplicitCredentialsAreLeftUntouched":
                var anonymous = new AnonymousAWSCredentials(); Assert.Same(anonymous, connector.ResolveCredentials(new SqsCredentialOptions { Credentials = anonymous, CacheEnabled = true })); observed.Add(["false", false]); break;
            case "testStaticKeyAndSecretCredentialsAreLeftUntouched":
                var credentials = Assert.IsType<BasicAWSCredentials>(connector.ResolveCredentials(new SqsCredentialOptions { AccessKey = "static-key", SecretKey = "static-secret", CacheEnabled = true })).GetCredentials();
                observed.Add(["same", new Dictionary<string, string> { ["key"] = credentials.AccessKey, ["secret"] = credentials.SecretKey }]); break;
            case "testCredentialCacheHitsDoNotInvokeTheUnderlyingProvider":
                primary.Put("credentials", Set("cached-key", token: "cached-token")); observed.Add(["same", (await cache.ResolveAsync("credentials", Unexpected)).AccessKey]); break;
            case "testCredentialResolutionRefreshesCredentialsBeforeTheyExpire":
                primary.Put("credentials", Set("expiring-key", 30)); var fresh = await cache.ResolveAsync("credentials", () => Fetch("fresh-key"));
                observed.Add(["same", calls]); observed.Add(["same", fresh.AccessKey]); observed.Add(["same", Assert.IsType<AwsCredentialSet>(primary.Get("credentials")).AccessKey]); break;
            case "testCredentialResolutionReusesCredentialsRefreshedByAnotherProcess":
                var first = await cache.ResolveAsync("credentials", () => Fetch("shared-key")); var second = await cache.ResolveAsync("credentials", () => Fetch("shared-key"));
                observed.Add(["same", calls]); observed.Add(["same", first.AccessKey]); observed.Add(["same", second.AccessKey]); break;
            case "testCredentialResolutionCachesCredentialsWithoutAnExpiration":
                await cache.ResolveAsync("credentials", () => Fetch("constant-key", null)); var permanent = await cache.ResolveAsync("credentials", () => Fetch("constant-key", null));
                observed.Add(["same", calls]); observed.Add(["same", permanent.AccessKey]); break;
            case "testCredentialResolutionFallsBackToADirectFetchWhenTheCacheStoreIsUnavailable":
                cache = new AwsCredentialCache(() => throw new InvalidOperationException("Cache store is down."), clock: clock);
                observed.Add(["same", (await cache.ResolveAsync("credentials", () => Fetch("direct-key", null))).AccessKey]); break;
            case "testCredentialsAreServedFromTheFallbackStoreWhenThePrimaryStoreIsUnavailable":
                fallback.Put("credentials", Set("fallback-key", token: "fallback-token")); cache = new AwsCredentialCache(() => throw new InvalidOperationException("Cache store is down."), () => fallback, clock);
                observed.Add(["same", (await cache.ResolveAsync("credentials", Unexpected)).AccessKey]); break;
            case "testCredentialsAreWrittenThroughToTheFallbackStore":
                cache = new AwsCredentialCache(() => primary, () => fallback, clock); await cache.ResolveAsync("credentials", () => Fetch("shared-key"));
                observed.Add(["same", Assert.IsType<AwsCredentialSet>(primary.Get("credentials")).AccessKey]); observed.Add(["same", Assert.IsType<AwsCredentialSet>(fallback.Get("credentials")).AccessKey]); break;
            case "testThePrimaryStoreIsPreferredOverTheFallbackStore":
                primary.Put("credentials", Set("primary-key")); fallback.Put("credentials", Set("fallback-key")); cache = new AwsCredentialCache(() => primary, () => fallback, clock);
                observed.Add(["same", (await cache.ResolveAsync("credentials", Unexpected)).AccessKey]); break;
            case "testCredentialResolutionFallsBackToADirectFetchWhenEveryCacheStoreIsUnavailable":
                cache = new AwsCredentialCache(() => throw new InvalidOperationException("Cache store is down."), () => throw new InvalidOperationException("Fallback store is down too."), clock);
                observed.Add(["same", (await cache.ResolveAsync("credentials", () => Fetch("direct-key", null))).AccessKey]); break;
            case "testCredentialsCacheKeyIsScopedToThePodIdentityAndConnection":
                var identity = "http://169.254.170.23/v1/credentials"; string? Environment(string name) => name == "AWS_CONTAINER_CREDENTIALS_FULL_URI" ? identity : null;
                var options = new SqsCredentialOptions { Region = "us-east-2", Prefix = "prefix" }; var key = SqsConnector.CredentialsCacheKey(options, Environment);
                options.Region = "us-west-2"; Assert.NotEqual(key, SqsConnector.CredentialsCacheKey(options, Environment)); observed.Add(["notSame", true]);
                options.Region = "us-east-2"; options.Prefix = "other-prefix"; Assert.NotEqual(key, SqsConnector.CredentialsCacheKey(options, Environment)); observed.Add(["notSame", true]);
                options.Prefix = "prefix"; identity = "http://169.254.170.23/v1/other-credentials"; Assert.NotEqual(key, SqsConnector.CredentialsCacheKey(options, Environment)); observed.Add(["notSame", true]); break;
            default: throw new InvalidOperationException(source);
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(observed)), source + "\n" + JsonSerializer.Serialize(observed));
    }
    [Fact]
    public void IdentityScopeKeysMatchTheNativeProviderAndPodVectors()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "aws-credential-cache.json")));
        foreach (var row in fixture.RootElement.GetProperty("keyScopes").EnumerateArray())
        {
            var configuration = row.GetProperty("config"); var environment = row.GetProperty("environment");
            string? Setting(string name) => configuration.ValueKind == JsonValueKind.Object && configuration.TryGetProperty(name, out var value) ? value.GetString() : null;
            string? Environment(string name) => environment.ValueKind == JsonValueKind.Object && environment.TryGetProperty(name, out var value) ? value.GetString() : null;
            var options = new SqsCredentialOptions { Region = Setting("region"), Prefix = Setting("prefix"), Suffix = Setting("suffix") };
            if (configuration.ValueKind == JsonValueKind.Object && configuration.TryGetProperty("credentials", out var credentials)) options.Provider = credentials.GetProperty("provider").GetString();
            Assert.Equal(row.GetProperty("key").GetString(), SqsConnector.CredentialsCacheKey(options, Environment));
        }
    }
    internal sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
