using System.Diagnostics.CodeAnalysis;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

// Ported from SessionStoreTest at the pinned Laravel revision in tools/upstream.json.
public sealed class SessionDataOperationsTests
{
    [Fact]
    public void SelectsDataWithoutChangingTheSession()
    {
        var session = CreateSession();
        session.Put(new Dictionary<string, object?> { ["foo"] = "bar", ["bar"] = "baz", ["qu"] = "ux" });
        var only = session.Only("qu", "missing");
        Assert.Equal("ux", Assert.Single(only).Value.GetString());
        var except = session.Except("foo");
        Assert.Equal(new[] { "bar", "qu" }, except.Keys.Order().ToArray());
        Assert.Equal("baz", except["bar"].GetString());
        Assert.Equal("bar", session.Get<string>("foo"));
        Assert.Empty(session.Only());
        Assert.Equal(3, session.Except().Count);
    }

    [Fact]
    public void ExcludesNestedPathsWhileOnlySelectsTopLevelKeys()
    {
        var session = CreateSession();
        session.Put("profile.name", "Taylor");
        session.Put("profile.password", "secret");
        Assert.Empty(session.Only("profile.name"));
        var profile = session.Except("profile.password")["profile"];
        Assert.Equal("Taylor", profile.GetProperty("name").GetString());
        Assert.False(profile.TryGetProperty("password", out _));
        Assert.Equal("secret", session.Get<string>("profile.password"));
    }

    [Fact]
    public void ReplacesSuppliedKeysAndPreservesOtherData()
    {
        var session = CreateSession();
        session.Put("foo", "bar");
        session.Put("qu", "ux");
        session.Replace(new Dictionary<string, object?> { ["foo"] = "baz", ["profile.name"] = "Taylor" });
        Assert.Equal("baz", session.Get<string>("foo"));
        Assert.Equal("ux", session.Get<string>("qu"));
        Assert.Equal("Taylor", session.Get<string>("profile.name"));
        Assert.Equal("baz", session.Remove<string>("foo"));
        Assert.True(session.Missing("foo"));
        Assert.Null(session.Remove<string>("foo"));
    }

    [Fact]
    public void RemembersMissingAndNullValuesAndSkipsTheFactoryForExistingValues()
    {
        var session = CreateSession();
        var calls = 0;
        string Factory() { calls++; return "bar"; }
        Assert.Equal("bar", session.Remember("foo", Factory));
        Assert.Equal("bar", session.Get<string>("foo"));
        Assert.Equal("bar", session.Remember<string>("foo", () => throw new InvalidOperationException()));
        session.Put<string?>("profile.name", null);
        Assert.Equal("bar", session.Remember("profile.name", Factory));
        Assert.Equal(2, calls);
        session.Put("false", false);
        Assert.False(session.Remember("false", () => true));
        session.Put("zero", 0);
        Assert.Equal(0, session.Remember("zero", () => 1));
    }

    [Fact]
    public void DoesNotStoreAFailedRememberFactory()
    {
        var session = CreateSession();
        Assert.Throws<InvalidOperationException>(() => session.Remember<string>("foo", () => throw new InvalidOperationException()));
        Assert.True(session.Missing("foo"));
    }

    [Theory]
    [InlineData(1, 6, 10, 1)]
    [InlineData(-1, 4, 0, -1)]
    public void UpdatesAndReturnsCounters(int direction, long first, long second, long absent)
    {
        var session = CreateSession();
        session.Put("foo", 5);
        long Change(string key, long amount = 1) => direction == 1
            ? session.Increment(key, amount) : session.Decrement(key, amount);
        Assert.Equal(first, Change("foo"));
        Assert.Equal(first, session.Get<long>("foo"));
        Assert.Equal(second, Change("foo", 4));
        Assert.Equal(second, session.Get<long>("foo"));
        Assert.Equal(absent, Change("bar"));
        Assert.Equal(absent, session.Get<long>("bar"));
        Assert.Equal(absent, Change("nested.count"));
        Assert.Equal(absent, session.Get<long>("nested.count"));
    }

    [Fact]
    public void ChecksAllOrAnyKeysAndDistinguishesNullFromMissing()
    {
        var session = CreateSession();
        session.Put("foo", "bar");
        session.Put<string?>("baz", null);
        session.Put("hulk.one", true);
        Assert.True(session.Exists("foo", "baz"));
        Assert.False(session.Exists("foo", "baz", "bogus"));
        Assert.True(session.Exists("hulk.one"));
        Assert.False(session.Has("foo", "baz"));
        Assert.True(session.Has("foo", "hulk.one"));
        Assert.True(session.HasAny("missing", "foo"));
        Assert.False(session.HasAny("missing", "baz"));
        Assert.False(session.Missing("foo", "baz"));
        Assert.True(session.Missing("foo", "bogus"));
        Assert.True(session.Exists());
        Assert.True(session.Has());
        Assert.False(session.HasAny());
        Assert.False(session.Missing());
    }

    private static SessionStore CreateSession() => new(new MemorySession());

    [Fact]
    public void PreservesJsonNumberPrecisionDuringNestedReadsAndUpdates()
    {
        var session = CreateSession();
        const decimal precise = 12345678901234567890.123456789m;
        const ulong large = ulong.MaxValue;
        session.Put("account", new { balance = precise, id = large, name = "Taylor" });
        session.Put("amounts", new[] { precise, 1m });
        Assert.Equal(precise, session.Get<decimal>("account.balance"));
        Assert.Equal(large, session.Get<ulong>("account.id"));
        Assert.Equal(precise, session.Get<decimal>("amounts.0"));

        session.Put("account.name", "Otwell");
        session.Put("amounts.1", 2m);
        Assert.Equal(precise, session.Get<decimal>("account.balance"));
        Assert.Equal(large, session.Get<ulong>("account.id"));
        Assert.Equal(new[] { precise, 2m }, session.Get<decimal[]>("amounts"));

        session.Forget("account.name");
        Assert.Equal(precise, session.Get<decimal>("account.balance"));
        Assert.Equal(large, session.Get<ulong>("account.id"));
        var snapshot = session.Except("account.id");
        Assert.Equal(precise, snapshot["account"].GetProperty("balance").GetDecimal());
        Assert.False(snapshot["account"].TryGetProperty("id", out _));
        Assert.Equal(large, session.Get<ulong>("account.id"));
    }

    private sealed class MemorySession : ISession
    {
        private readonly Dictionary<string, byte[]> values = new(StringComparer.Ordinal);
        public bool IsAvailable => true;
        public string Id => "session-data-tests";
        public IEnumerable<string> Keys => values.Keys;
        public void Clear() => values.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => values.Remove(key);
        public void Set(string key, byte[] value) => values[key] = value;
        public bool TryGetValue(string key, [NotNullWhen(true)] out byte[]? value) => values.TryGetValue(key, out value);
    }
}
