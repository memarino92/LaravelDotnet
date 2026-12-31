using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class TappableTests
{
    private sealed class NamedTarget
    {
        public string? Name { get; private set; }
        public void SetName(string name) => Name = name;
    }
    private sealed class NameSetter
    {
        public void Invoke(NamedTarget target) => target.SetName("MyName");
    }

    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tappable.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedTappableCases(string source, string json)
    {
        using var row = JsonDocument.Parse(json);
        var target = new NamedTarget();
        NamedTarget returned;
        switch (source)
        {
            case "testTappableClassWithCallback": returned = target.Tap(value => value.SetName("MyName")); break;
            case "testTappableClassWithInvokableClass": returned = target.Tap(new NameSetter().Invoke); break;
            case "testTappableClassWithoutCallback": returned = target.Tap().Apply(value => value.SetName("MyName")); break;
            case "testTappableClassWithNoneInvokableClass":
                // Non-callable CLR objects are rejected by the compiler; a missing delegate is rejected at runtime.
                Assert.Equal("Error", row.RootElement.GetProperty("error").GetString());
                Assert.Throws<ArgumentNullException>(() => target.Tap((Action<NamedTarget>)null!));
                Assert.Null(target.Name);
                return;
            default: throw new InvalidOperationException($"Unported upstream Tappable case {source}.");
        }
        Assert.Same(target, returned);
        Assert.Equal(row.RootElement.GetProperty("assertions")[0].GetString(), returned.Name);
    }

    [Fact]
    public void ProxyDiscardsResultsAndRunsExactlyOnce()
    {
        var target = new NamedTarget();
        var calls = 0;
        Assert.Same(target, target.Tap().Apply(value => { calls++; value.SetName("changed"); return "discarded"; }));
        Assert.Equal(1, calls);
        Assert.Same(target, target.Tap(value => { calls++; return 42; }));
        Assert.Equal(2, calls);
        Assert.Equal("changed", target.Name);
        var error = new InvalidOperationException("callback failed");
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => target.Tap().Apply((Action<NamedTarget>)(_ => throw error))));
        Assert.Throws<ArgumentNullException>(() => target.Tap().Apply((Action<NamedTarget>)null!));
        Assert.Throws<ArgumentNullException>(() => target.Tap().Apply((Func<NamedTarget, string>)null!));
    }

    [Fact]
    public void TapSupportsNullValuesAndDoesNotEnumerateLazyTargets()
    {
        string? value = null;
        Assert.Null(value.Tap(item => Assert.Null(item)));
        var enumerations = 0;
        IEnumerable<object?> Source() { enumerations++; yield return "one"; }
        var lazy = LazyCollection.FromFactory(Source);
        Assert.Same(lazy, lazy.Tap().Apply(target => target.Take(1)));
        Assert.Equal(0, enumerations);
        Assert.Single(lazy);
        Assert.Equal(1, enumerations);
    }
}
