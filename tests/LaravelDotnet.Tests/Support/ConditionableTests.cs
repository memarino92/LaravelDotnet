using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Tests.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class ConditionableTests
{
    private sealed class Logger
    {
        public List<object?> Values { get; } = [];
        public bool Toggle { get; private set; }
        public Logger Log(params object?[] values) { Values.AddRange(values); return this; }
        public bool Has(string value) => Values.Contains(value);
        public Logger Flip() { Toggle = !Toggle; return this; }
    }
    public static IEnumerable<object[]> OriginalCases() => Rows("cases");
    public static IEnumerable<object[]> MatrixCases() => Rows("matrix");
    private static IEnumerable<object[]> Rows(string property)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "conditionable.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty(property).EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    private static void EqualJson(JsonElement expected, object? actual) =>
        Assert.Equal(JsonSerializer.Serialize(FilePresenceValidationTests.Native(expected)), JsonSerializer.Serialize(actual));

    [Theory]
    [MemberData(nameof(OriginalCases))]
    public void PinnedSourceMethods(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var source = row.GetProperty("source").GetString()!;
        var unless = source.Contains("Unless", StringComparison.Ordinal);
        var observed = new List<List<object?>>();
        if (source.EndsWith("Proxy", StringComparison.Ordinal))
        {
            var first = new Logger();
            if (unless) first.Unless(true).Apply(log => log.Log("one")).Unless(false).Apply(log => log.Log("two"));
            else first.When(true).Apply(log => log.Log("one")).When(false).Apply(log => log.Log("two"));
            observed.Add(first.Values);
            var logger = new Logger().Log("init");
            if (unless)
            {
                logger.Unless(log => log.Has("init")).Apply(log => log.Log("one"))
                    .Unless(log => log.Has("missing")).Apply(log => log.Log("two"))
                    .Unless().Capture(log => log.Has("init")).Apply(log => log.Log("three"))
                    .Unless().Capture(log => log.Has("missing")).Apply(log => log.Log("four"))
                    .Unless().Capture(log => log.Toggle).Apply(log => log.Log("five"))
                    .Flip().Unless().Capture(log => log.Toggle).Apply(log => log.Log("six"));
            }
            else
            {
                logger.When(log => log.Has("init")).Apply(log => log.Log("one"))
                    .When(log => log.Has("missing")).Apply(log => log.Log("two"))
                    .When().Capture(log => log.Has("init")).Apply(log => log.Log("three"))
                    .When().Capture(log => log.Has("missing")).Apply(log => log.Log("four"))
                    .When().Capture(log => log.Toggle).Apply(log => log.Log("five"))
                    .Flip().When().Capture(log => log.Toggle).Apply(log => log.Log("six"));
            }
            observed.Add(logger.Values);
        }
        else
        {
            var isDefault = source.Contains("Default", StringComparison.Ordinal);
            var truthy = unless == isDefault;
            for (var index = 0; index < 2; index++)
            {
                var logger = new Logger();
                if (index == 1 && truthy) logger.Log("init");
                object? condition = index == 0 ? (truthy ? 2 : null) : (Func<Logger, object?>)(log => log.Has(truthy ? "init" : "missing"));
                Logger? Selected(Logger log, object? value) { log.Log(unless ? "unless" : "when", value); return null; }
                Logger? Fallback(Logger log, object? value) { log.Log("default", value); return null; }
                var returned = unless ? logger.Unless(condition, Selected, Fallback) : logger.When(condition, Selected, Fallback);
                Assert.Same(logger, returned);
                observed.Add(logger.Values);
            }
        }
        EqualJson(row.GetProperty("assertions"), observed);
    }

    [Theory]
    [MemberData(nameof(MatrixCases))]
    public void CallbackMatrix(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var logger = new Logger();
        var calls = 0;
        var condition = FilePresenceValidationTests.Native(row.GetProperty("condition"));
        var returned = FilePresenceValidationTests.Native(row.GetProperty("returned"));
        object? value = row.GetProperty("resolver").GetBoolean() ? (Func<Logger, object?>)(_ => { calls++; return condition; }) : condition;
        object? Selected(Logger log, object? resolved) { log.Log("selected", resolved); return returned; }
        object? Fallback(Logger log, object? resolved) { log.Log("default", resolved); return returned; }
        Func<Logger, object?, object?>? fallback = row.GetProperty("fallback").GetBoolean() ? Fallback : null;
        var result = row.GetProperty("method").GetString() == "unless" ? logger.UnlessResult(value, Selected, fallback) : logger.WhenResult(value, Selected, fallback);
        Assert.Equal(row.GetProperty("calls").GetInt32(), calls);
        EqualJson(row.GetProperty("log"), logger.Values);
        Assert.Equal(row.GetProperty("sameTarget").GetBoolean(), ReferenceEquals(logger, result));
        if (!ReferenceEquals(logger, result)) EqualJson(row.GetProperty("result"), result);
    }

    [Fact]
    public void ConditionsAndProxySelectorsRunOnceAndExceptionsStayUnwrapped()
    {
        var logger = new Logger();
        var calls = 0;
        Func<Logger, bool> condition = _ => { calls++; return false; };
        Assert.Same(logger, logger.When(condition).Apply(_ => throw new InvalidOperationException()));
        Assert.Equal(1, calls);
        var error = new InvalidOperationException("condition failed");
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => logger.When((Func<Logger, bool>)(_ => throw error))));
        Assert.Null(logger.When(true).Select(_ => null));
        Assert.Same(logger, logger.When(false).Select(_ => throw error));
        Assert.Throws<InvalidOperationException>(() => logger.When().Apply(_ => { }));
        var proxy = logger.When().Capture(_ => { calls++; return true; });
        Assert.Equal(2, calls);
        Assert.Throws<InvalidOperationException>(() => proxy.Capture(_ => throw error));
        Assert.Same(logger, proxy.Apply(_ => calls++));
        Assert.Equal(3, calls);
        var replacement = new Logger();
        Assert.Same(replacement, logger.When(true, (_, _) => replacement));
        Assert.Same(logger, logger.Unless(false, (_, _) => null));
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => logger.When(true, (_, _) => throw error)));
        Assert.Throws<ArgumentNullException>(() => logger.When(true, (Func<Logger, object?, Logger?>)null!));
        Assert.Throws<ArgumentNullException>(() => logger.WhenResult(true, null!));
        Assert.Same(logger, logger.When().Condition(false).Apply(_ => throw error));
    }

    [Fact]
    public void CollectionsResolveConditionsAndLazyTargetsStayDeferred()
    {
        var collection = new Collection(new[] { "one" });
        Func<Collection, bool> condition = rows => rows.Count == 0;
        Assert.Same(collection, collection.When(condition, (_, _) => throw new InvalidOperationException()));
        var calls = 0;
        var lazy = LazyCollection.FromFactory(() => { calls++; return new[] { "one" }; });
        Assert.Same(lazy, lazy.When(true, (target, _) => target));
        Assert.Equal(0, calls);
        Assert.Single(lazy);
        Assert.Equal(1, calls);
    }
}
