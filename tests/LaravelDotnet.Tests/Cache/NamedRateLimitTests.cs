using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.Cache;
using LaravelDotnet.Cache.RateLimiting;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public sealed class NamedRateLimitTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "named-rate-limits.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void DefinitionsAndPoliciesMatchEveryOriginalLaravelCase(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var limiter = new RateLimiter(new CacheRepository(new ArrayCacheStore(new FixedClock()))); RateLimitPolicy? policy = null;
        if (source == "wide-window-value")
        {
            Assert.Equal(row.GetProperty("hit").GetInt64(), limiter.Hit("wide", row.GetProperty("decaySeconds").GetInt64()));
            Assert.Equal(row.GetProperty("availableIn").GetInt64(), limiter.AvailableIn("wide")); Assert.Equal(row.GetProperty("remaining").GetInt64(), limiter.Remaining("wide", long.MaxValue)); return;
        }
        if (source == "fallback-key-values") { Assert.Equal(row.GetProperty("result").GetString(), new Limit(Decode(row.GetProperty("key")), 3, 60).FallbackKey()); return; }
        if (source == "unlimited-value") { AssertJson(row.GetProperty("result"), Snapshot(Limit.None())); return; }
        if (source == "limit-option-values")
        {
            var limit = new Limit(); Assert.Same(limit, limit.By("user").After((Func<object?, bool>)(_ => true)).Response((Func<int>)(() => 429)));
            AssertJson(row.GetProperty("result"), Snapshot(limit)); Assert.Equal(row.GetProperty("afterResult").GetBoolean(), limit.AfterCallback!.DynamicInvoke(new object?[] { null }));
            Assert.Equal(row.GetProperty("responseResult").GetInt32(), limit.ResponseCallback!.DynamicInvoke()); return;
        }
        if (source == "duplicate-key-values")
        {
            var keys = row.GetProperty("keys").EnumerateArray().Select(Decode).ToArray(); limiter.For("matrix", () => keys.Select(key => Limit.PerSecond(3).By(key)).ToArray());
            AssertJson(row.GetProperty("result"), Snapshot(limiter.Limiter("matrix")!())); return;
        }
        if (source == "shared-limit-values")
        {
            var shared = Limit.PerSecond(3).By("shared"); limiter.For("shared", () => new[] { shared, shared });
            AssertJson(row.GetProperty("first"), Snapshot(limiter.Limiter("shared")!())); AssertJson(row.GetProperty("second"), Snapshot(limiter.Limiter("shared")!())); return;
        }
        try
        {
            foreach (var step in row.GetProperty("events").EnumerateArray())
            {
                var args = step.TryGetProperty("arguments", out var arguments) ? arguments.EnumerateArray().Select(Decode).ToArray() : [];
                switch (step.GetProperty("op").GetString())
                {
                    case "construct":
                        var limit = step.GetProperty("kind").GetString() == "global-limit" ? new GlobalLimit((long)args[0]!, (long)args[1]!) : new Limit(args[0], (long)args[1]!, (long)args[2]!);
                        AssertJson(step.GetProperty("result"), Snapshot(limit)); break;
                    case "factory":
                        var count = args.Length > 0 ? (long)args[0]! : 0; var decay = args.Length > 1 ? (long)args[1]! : 1;
                        var definition = step.GetProperty("method").GetString() switch
                        {
                            "perSecond" => Limit.PerSecond(count, decay), "perMinute" => Limit.PerMinute(count, decay),
                            "perMinutes" => Limit.PerMinutes(count, decay), "perHour" => Limit.PerHour(count, decay), "perDay" => Limit.PerDay(count, decay), "none" => Limit.None(), _ => throw new InvalidOperationException(),
                        };
                        AssertJson(step.GetProperty("result"), Snapshot(definition)); break;
                    case "register":
                        var name = Decode(step.GetProperty("name"));
                        if (source.Contains("OriginKey", StringComparison.Ordinal)) limiter.For<string>(name, key => new[] { Limit.PerSecond(3).By(key), Limit.PerMinute(5).By(key) });
                        else limiter.For(name, () => Limit.PerMinute(100));
                        break;
                    case "lookup": policy = limiter.Limiter(Decode(step.GetProperty("name"))); Assert.Equal(step.GetProperty("exists").GetBoolean(), policy is not null); break;
                    case "resolve": AssertJson(step.GetProperty("result"), Snapshot(policy!(args.Length == 0 ? null : args[0]))); break;
                    case "too-many": Assert.Equal(step.GetProperty("result").GetBoolean(), limiter.TooManyAttempts(step.GetProperty("key").GetString()!, step.GetProperty("maxAttempts").GetInt64())); break;
                    case "hit": Assert.Equal(step.GetProperty("result").GetInt64(), limiter.Hit(step.GetProperty("key").GetString()!, step.GetProperty("decaySeconds").GetInt32())); break;
                    case "macro": RateLimiter.Macro(step.GetProperty("name").GetString()!, (Func<string>)(() => "bar")); break;
                    case "macro-invoke": Assert.Equal(step.GetProperty("result").GetString(), limiter.InvokeMacro(step.GetProperty("name").GetString()!, args)); break;
                    default: throw new InvalidOperationException();
                }
            }
        }
        finally { if (source.EndsWith("testMacroable", StringComparison.Ordinal)) RateLimiter.FlushMacros(); }
    }
    [Fact]
    public void LookupCapturesTheCurrentRegistrationAndSupportsTypedContexts()
    {
        var limiter = new RateLimiter(new CacheRepository(new ArrayCacheStore(new FixedClock())));
        Assert.Null(limiter.Limiter("missing")); limiter.For<string>("user", user => Limit.PerMinute(3).By(user));
        var previous = limiter.Limiter("user")!; limiter.For("user", () => Limit.None());
        Assert.IsType<Unlimited>(limiter.Limiter("user")!()); Assert.Equal("abc", Assert.IsType<Limit>(previous("abc")).Key);
        var error = new InvalidOperationException("policy"); limiter.For("error", _ => throw error);
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => limiter.Limiter("error")!()));
    }
    [Fact]
    public void WideAttemptCountsRemainUsableWithoutNarrowingToInt32()
    {
        var limiter = new RateLimiter(new CacheRepository(new ArrayCacheStore(new FixedClock())));
        Assert.False(limiter.TooManyAttempts("wide", long.MaxValue)); Assert.Equal(long.MaxValue, Limit.None().MaxAttempts);
        Assert.Null(new Limit(null).Key); Assert.Equal("", new Limit().Key);
    }
    private static object? Snapshot(object? value) => value switch
    {
        Limit limit => new { type = limit is Unlimited ? "unlimited" : limit is GlobalLimit ? "global-limit" : "limit", key = limit.Key, maxAttempts = limit.MaxAttempts, decaySeconds = limit.DecaySeconds, after = limit.AfterCallback is not null, response = limit.ResponseCallback is not null },
        IEnumerable<Limit> limits => limits.Select(Snapshot).ToArray(), _ => value,
    };
    private static void AssertJson(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + expected + "\nActual: " + JsonSerializer.Serialize(actual));
    private static object? Decode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetInt64(out var integer) ? (object)integer : value.GetDouble(),
        JsonValueKind.Array => value.EnumerateArray().Select(Decode).ToArray(),
        JsonValueKind.Object when value.GetProperty("type").GetString() == "enum" => value.GetProperty("class").GetString() == "BackedEnumNamedRateLimiter" ? (object)BackedEnumNamedRateLimiter.API : UnitEnumNamedRateLimiter.THIRD_PARTY,
        _ => throw new InvalidOperationException(),
    };
    private sealed class FixedClock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 1, 31, 12, 0, 0, TimeSpan.Zero); }
    private enum BackedEnumNamedRateLimiter { [JsonStringEnumMemberName("api")] API }
    private enum UnitEnumNamedRateLimiter { [JsonStringEnumMemberName("THIRD_PARTY")] THIRD_PARTY }
}
