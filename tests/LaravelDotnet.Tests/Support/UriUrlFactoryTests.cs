using System.Text.Json;
using LaravelDotnet.Routing;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class UriUrlFactoryTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "uri-url-factories.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void FactoriesMatchPinnedLaravel(string source, string json)
    {
        using var fixture = JsonDocument.Parse(json); var row = fixture.RootElement;
        var generator = new RecordingGenerator(row.GetProperty("generatorCalls"));
        UriValue.WithUrlGenerator(generator, () =>
        {
            if (source == "test_can_build_special_urls")
            {
                var values = new[] { UriValue.To(""), UriValue.Route(""), UriValue.SignedRoute(""), UriValue.TemporarySignedRoute("", ""), UriValue.Action("") };
                var assertions = row.GetProperty("assertions").EnumerateArray().ToArray(); Assert.Equal(values.Length, assertions.Length);
                for (var index = 0; index < values.Length; index++) UriValueTests.Compare(assertions[index].GetProperty("expected"), values[index].Value(), source);
            }
            else
            {
                var arguments = row.GetProperty("arguments").EnumerateArray().Select(UriValueTests.Decode).ToArray();
                var result = Invoke(row.GetProperty("method").GetString()!, arguments);
                UriValueTests.Compare(row.GetProperty("value"), result.Value(), source);
            }
            generator.Verify(); return true;
        });
    }
    private static UriValue Invoke(string method, object?[] arguments) => method switch
    {
        "to" => UriValue.To((string)arguments[0]!),
        "route" => arguments.Length == 1 ? UriValue.Route(arguments[0]) : UriValue.Route(arguments[0], arguments[1], (bool)arguments[2]!),
        "signedRoute" => arguments.Length == 1 ? UriValue.SignedRoute(arguments[0]) : UriValue.SignedRoute(arguments[0], arguments[1], arguments[2], (bool)arguments[3]!),
        "temporarySignedRoute" => arguments.Length == 2 ? UriValue.TemporarySignedRoute(arguments[0], arguments[1]) : UriValue.TemporarySignedRoute(arguments[0], arguments[1], arguments[2], (bool)arguments[3]!),
        "action" => arguments.Length == 1 ? UriValue.Action(arguments[0]) : UriValue.Action(arguments[0], arguments[1], (bool)arguments[2]!),
        _ => throw new InvalidOperationException("Unknown URI factory: " + method)
    };
    private sealed class RecordingGenerator(JsonElement expected) : IUriUrlGenerator
    {
        private int calls;
        private string Call(string method, params object?[] arguments)
        {
            var row = expected[calls++]; Assert.Equal(row.GetProperty("method").GetString(), method);
            var wanted = row.GetProperty("arguments").EnumerateArray().ToArray(); Assert.Equal(wanted.Length, arguments.Length);
            for (var index = 0; index < arguments.Length; index++) UriValueTests.Compare(wanted[index], arguments[index], method + " argument " + index);
            return (string)UriValueTests.Decode(row.GetProperty("result"))!;
        }
        public string To(string path) => Call("to", path);
        public string Route(object? name, object? parameters, bool absolute) => Call("route", name, parameters, absolute);
        public string SignedRoute(object? name, object? parameters, object? expiration, bool absolute) => Call("signedRoute", name, parameters, expiration, absolute);
        public string Action(object? action, object? parameters, bool absolute) => Call("action", action, parameters, absolute);
        internal void Verify() => Assert.Equal(expected.GetArrayLength(), calls);
    }
    private sealed class Generator(string value) : IUriUrlGenerator
    {
        public string To(string path) => value + path;
        public string Route(object? name, object? parameters, bool absolute) => value;
        public string SignedRoute(object? name, object? parameters, object? expiration, bool absolute) => value;
        public string Action(object? action, object? parameters, bool absolute) => value;
    }
    [Fact]
    public async Task ResolverScopesRestoreAfterFailuresAndIsolateConcurrentFlows()
    {
        var parent = new Generator("https://parent.example/"); var previous = UriValue.SetUrlGeneratorResolver(() => parent);
        try
        {
            Assert.Throws<InvalidOperationException>(() => UriValue.WithUrlGenerator<bool>(new Generator("https://inner.example/"), () => { Assert.Equal("inner.example", UriValue.To("").Host()); throw new InvalidOperationException(); }));
            Assert.Same(parent, UriValue.GetUrlGenerator());
            await Assert.ThrowsAsync<InvalidOperationException>(() => UriValue.WithUrlGeneratorAsync<bool>(new Generator("https://inner.example/"), async () => { await Task.Yield(); throw new InvalidOperationException(); }));
            Assert.Same(parent, UriValue.GetUrlGenerator());
            var hosts = await Task.WhenAll(Enumerable.Range(0, 5).Select(index => UriValue.WithUrlGeneratorAsync(new Generator($"https://child{index}.example/"), async () => { await Task.Yield(); return UriValue.To("").Host(); })));
            Assert.Equal(Enumerable.Range(0, 5).Select(index => $"child{index}.example"), hosts);
            Assert.Same(parent, UriValue.GetUrlGenerator());
            UriValue.SetUrlGeneratorResolver(null); Assert.Throws<InvalidOperationException>(() => UriValue.To("path"));
        }
        finally { UriValue.SetUrlGeneratorResolver(previous); }
    }
    [Fact]
    public void ResolverIsEvaluatedForEachFactoryAndOutputUsesNormalUriValidation()
    {
        var calls = 0; var previous = UriValue.SetUrlGeneratorResolver(() => new Generator($"https://host{++calls}.example/"));
        try
        {
            Assert.Equal("host1.example", UriValue.To("").Host()); Assert.Equal("host2.example", UriValue.Route("name").Host());
            UriValue.SetUrlGeneratorResolver(() => new Generator("bad uri\n")); Assert.Throws<UriFormatException>(() => UriValue.To(""));
        }
        finally { UriValue.SetUrlGeneratorResolver(previous); }
    }
}
