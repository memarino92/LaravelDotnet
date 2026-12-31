using System.Reflection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Tests.Validation;
using LaravelDotnet.Validation;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class MacroableTests
{
    [Fact]
    public void DelegateSignatureDistinguishesScalarObjectsFromArgumentArrays()
    {
        var registry = new MacroRegistry(typeof(EmptyMacroable));
        Func<object?, string> scalar = value => Assert.IsType<string>(value);
        Func<object?[], string> variadic = arguments => string.Join(",", arguments);
        registry.Register("scalar", scalar);
        registry.Register("variadic", variadic);
        registry.Register("json", Str.IsJson);
        Assert.Equal("value", registry.InvokeStatic("scalar", "value"));
        Assert.Equal("one,two", registry.InvokeStatic("variadic", "one", "two"));
        Assert.Equal(true, registry.InvokeStatic("json", "{}"));
    }

    private sealed class EmptyMacroable;
    private sealed class TestMacroable { public string InstanceValue => "instance"; public static string StaticValue => "static"; }
    private class TestMixin
    {
        public MacroCallback methodOne() => (context, arguments) => context.InvokeMacro("methodTwo", arguments);
        protected MacroCallback methodTwo() => (context, arguments) => context.Target<TestMacroable>().InstanceValue + "-" + arguments[0];
        protected Func<string> methodThree() => () => "foo";
        private Func<string> hidden() => () => "private";
    }
    private sealed class CallableMacro { public string Invoke(string value = "Default") => "object:" + value; }
    private static string Greet(string name = "Guest") => "Hello, " + name;

    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "macroable.json")));
        var number = 0; foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    private static object? Callback(JsonElement definition) => definition.GetProperty("kind").GetString() switch
    {
        "constant" => (Func<object?>)(() => FilePresenceValidationTests.Native(definition.GetProperty("value"))),
        "null" => null,
        "receiver" => (MacroCallback)((context, _) => context.Target<TestMacroable>().InstanceValue),
        "staticScope" => (MacroCallback)((context, _) => { Assert.Equal(typeof(TestMacroable), context.HostType); return TestMacroable.StaticValue; }),
        "concatenate" => (Func<string, string, string>)((first, second) => first + " " + second),
        "greet" => (Func<string, string>)Greet,
        "variadic" => (Func<object?[], object?>)(arguments => arguments),
        "invokable" => new CallableMacro(),
        _ => throw new InvalidDataException("Unknown source macro body.")
    };

    [Theory, MemberData(nameof(ReferenceCases))]
    public void MatchesAllPinnedMacroableMethodsAndLifecycleScenarios(int number, string json)
    {
        using var document = JsonDocument.Parse(json);
        var hosts = new Dictionary<string, (MacroRegistry Registry, object Receiver)>
        {
            ["EmptyMacroable"] = (new(typeof(EmptyMacroable)), new EmptyMacroable()),
            ["TestMacroable"] = (new(typeof(TestMacroable)), new TestMacroable())
        };
        foreach (var operation in document.RootElement.GetProperty("events").EnumerateArray())
        {
            var label = operation.GetProperty("host").GetString()!; var host = hosts[label];
            var name = operation.TryGetProperty("name", out var method) ? method.GetString()! : "";
            switch (operation.GetProperty("op").GetString())
            {
                case "register": host.Registry.Register(name, Callback(operation.GetProperty("definition"))); break;
                case "mixin": host.Registry.Mixin(new TestMixin(), operation.GetProperty("replace").GetBoolean()); Assert.False(host.Registry.HasMacro("hidden")); break;
                case "has": Assert.Equal(operation.GetProperty("expected").GetBoolean(), host.Registry.HasMacro(name)); break;
                case "flush": host.Registry.FlushMacros(); break;
                case "invoke":
                    var arguments = operation.GetProperty("arguments").EnumerateArray().Select(FilePresenceValidationTests.Native).ToArray();
                    object? Invoke() => operation.GetProperty("mode").GetString() == "static" ? host.Registry.InvokeStatic(name, arguments) : host.Registry.Invoke(host.Receiver, name, arguments);
                    if (operation.TryGetProperty("error", out var error))
                    {
                        var actual = Assert.Throws<MissingMethodException>(Invoke).Message.Replace(host.Registry.HostType.FullName!, label, StringComparison.Ordinal);
                        Assert.Equal(error.GetString(), actual);
                    }
                    else NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(operation.GetProperty("expected")), Invoke(), $"Macro scenario {number}");
                    break;
                default: throw new InvalidDataException("Unknown source macro event.");
            }
        }
    }

    private static string Join(int prefix = 2, params string[] values) => prefix + ":" + string.Join('|', values);
    [Fact]
    public void SupportsTypedOptionalVariadicAndInvokableCallbacks()
    {
        var registry = new MacroRegistry(typeof(EmptyMacroable));
        registry.Register("join", (Func<int, string[], string>)Join);
        Assert.Equal("2:", registry.InvokeStatic("join")); Assert.Equal("3:a|b", registry.InvokeStatic("join", 3, "a", "b"));
        Assert.Equal("4:c", registry.InvokeStatic("join", 4, new[] { "c" }));
        registry.Register("object", new CallableMacro()); Assert.Equal("object:Default", registry.InvokeStatic("object"));
        registry.Register("method", typeof(MacroableTests).GetMethod(nameof(Greet), BindingFlags.NonPublic | BindingFlags.Static));
        Assert.Equal("Hello, Guest", registry.InvokeStatic("method"));
        registry.Register("bad", new object()); Assert.True(registry.HasMacro("bad")); Assert.Throws<InvalidOperationException>(() => registry.InvokeStatic("bad"));
        registry.Register("nothing", null); Assert.False(registry.HasMacro("nothing")); Assert.Throws<MissingMethodException>(() => registry.InvokeStatic("nothing"));
        registry.Register("arguments", (object?[] arguments) => arguments); Assert.Equal(new object?[] { null }, registry.InvokeStatic("arguments", null));
    }

    private sealed class CountingMixin
    {
        public int Calls { get; private set; }
        public Func<string> value() { Calls++; return () => "mixed"; }
    }
    private class BaseMixin { protected static Func<string> inherited() => () => "base"; }
    private sealed class DerivedMixin : BaseMixin { public Func<string> local() => () => "child"; }
    [Fact]
    public void MixinsIncludeInheritedProtectedStaticFactories()
    {
        var registry = new MacroRegistry(typeof(EmptyMacroable)); registry.Mixin(new DerivedMixin());
        Assert.Equal("base", registry.InvokeStatic("inherited")); Assert.Equal("child", registry.InvokeStatic("local"));
    }
    [Fact]
    public void SkippedMixinFactoriesHaveNoSideEffectsAndExceptionsKeepTheirIdentity()
    {
        var registry = new MacroRegistry(typeof(EmptyMacroable)); var mixin = new CountingMixin();
        registry.Register("value", (Func<string>)(() => "existing")); registry.Mixin(mixin, replace: false);
        Assert.Equal(0, mixin.Calls); Assert.Equal("existing", registry.InvokeStatic("value"));
        registry.Mixin(mixin); Assert.Equal(1, mixin.Calls); Assert.Equal("mixed", registry.InvokeStatic("value"));
        var expected = new InvalidOperationException("macro failure"); registry.Register("fail", (Func<object?>)(() => throw expected));
        Assert.Same(expected, Assert.Throws<InvalidOperationException>(() => registry.InvokeStatic("fail")));
    }

    private class DerivedCollection(object? values) : Collection(values);
    [Fact]
    public void FrameworkHostsStayIsolatedAndCollectionMacrosReceiveTheirActualReceiver()
    {
        Rule.FlushMacros(); Str.FlushMacros(); Arr.FlushMacros(); Collection.FlushMacros(); LazyCollection.FlushMacros();
        try
        {
            Rule.Macro("shared", () => "rule"); Str.Macro("shared", () => "string"); Arr.Macro("shared", () => "array");
            Collection.Macro("shared", (MacroCallback)((context, _) => { Assert.IsType<DerivedCollection>(context.Receiver); Assert.Equal(typeof(DerivedCollection), context.HostType); return context.Target<Collection>().Count; }));
            LazyCollection.Macro("shared", (MacroCallback)((context, _) => context.Target<LazyCollection>().Take(1)));
            Assert.Equal("rule", Rule.InvokeMacro("shared")); Assert.Equal("string", Str.InvokeMacro("shared")); Assert.Equal("array", Arr.InvokeMacro("shared"));
            Assert.Equal(2, new DerivedCollection(new[] { 1, 2 }).InvokeMacro("shared"));
            var enumerations = 0; var lazy = LazyCollection.FromFactory(() => { enumerations++; return new[] { 1, 2 }; });
            var first = Assert.IsType<LazyCollection>(lazy.InvokeMacro("shared")); Assert.Equal(0, enumerations); Assert.Single(first); Assert.Equal(1, enumerations);
            Rule.FlushMacros(); Assert.False(Rule.HasMacro("shared")); Assert.True(Str.HasMacro("shared"));
        }
        finally { Rule.FlushMacros(); Str.FlushMacros(); Arr.FlushMacros(); Collection.FlushMacros(); LazyCollection.FlushMacros(); }
    }

    [Fact]
    public void VariadicMacrosCannotRewriteTheCallersArgumentArrayAndFlushKeepsCurrentInvocationAlive()
    {
        var registry = new MacroRegistry(typeof(EmptyMacroable));
        registry.Register("change", (object?[] arguments) => { arguments[0] = "changed"; registry.FlushMacros(); return arguments[0]; });
        object?[] arguments = ["original"];
        Assert.Equal("changed", registry.InvokeStatic("change", arguments)); Assert.Equal("original", arguments[0]);
        Assert.Throws<MissingMethodException>(() => registry.InvokeStatic("change"));
    }

    [Fact]
    public async Task RuleMacrosProduceHttpPoliciesWithoutReplacingDeclaredFactories()
    {
        Rule.FlushMacros();
        try
        {
            Rule.Macro("minimumName", (Func<int, StringValidationRule>)(minimum => Rule.String().Min(minimum)));
            Rule.Macro("required", () => "macro-value"); Assert.Equal("required", Rule.Required()); Assert.Equal("macro-value", Rule.InvokeMacro("required"));
            var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
            await using var app = builder.Build(); var handlers = 0;
            app.MapLaravelPost("/macro-policy", (JsonElement input) => { handlers++; return Results.NoContent(); })
                .WithJsonValidation(new Dictionary<string, object?> { ["name"] = new object[] { Rule.Required(), Rule.InvokeMacro("minimumName", 3)! } });
            await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            using var rejected = await client.PostAsJsonAsync("/macro-policy", new { name = "hi" });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, handlers);
            using var accepted = await client.PostAsJsonAsync("/macro-policy", new { name = "Taylor" });
            Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode); Assert.Equal(1, handlers); await app.StopAsync();
        }
        finally { Rule.FlushMacros(); }
    }
}
