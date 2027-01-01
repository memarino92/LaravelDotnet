using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.ConsoleSupport.Attributes;
using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleApplicationRegistrationTests
{
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));

    [Fact]
    public void DefaultIdentityCommandsAndEveryGlobalDefinitionFieldMatchNative()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); using var application = new ConsoleApplication(services, version: "testing");
        using var fixture = Fixture(); var defaults = fixture.RootElement.GetProperty("defaults");
        Assert.Equal(defaults.GetProperty("name").GetString(), application.Name); Assert.Equal(defaults.GetProperty("version").GetString(), application.Version);
        Assert.Equal(defaults.GetProperty("commands").EnumerateArray().Select(value => value.GetString()), application.All().Keys);
        var definition = application.Definition;
        var actual = new {
            arguments = definition.Arguments.Select(value => new { name = value.Name, required = value.IsRequired, array = value.IsArray, description = value.Description, @default = value.DefaultValue }),
            options = definition.Options.Select(value => new { name = value.Name, shortcut = value.Shortcut, acceptValue = value.AcceptsValue, valueRequired = value.IsValueRequired, valueOptional = value.IsValueOptional, array = value.IsArray, negatable = value.IsNegatable, description = value.Description, @default = value.DefaultValue }) };
        Equal(defaults.GetProperty("definition"), actual);
    }

    public static IEnumerable<object[]> Registrations()
    {
        using var fixture = Fixture(); foreach (var row in fixture.RootElement.GetProperty("registrations").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Registrations))]
    public void AttributeAndPropertyRegistrationRetainAliasesAndApplicationContext(string source, string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var starting = new List<ConsoleApplicationStarting>(); events.Listen<ConsoleApplicationStarting>(starting.Add);
        using var application = new ConsoleApplication(services, events, "testing");
        Type type = source switch { "CommandWithNoAliasViaAttribute" => typeof(NoAliasAttribute), "CommandWithAliasViaAttribute" => typeof(AliasAttribute), "CommandWithNoAliasViaProperty" => typeof(NoAliasProperty), "CommandWithAliasViaProperty" => typeof(AliasProperty), _ => throw new InvalidOperationException(source) };
        var result = application.Resolve(type); var command = application.Get("command-name");
        Assert.Equal(row.GetProperty("resolveReturnedNull").GetBoolean(), result is null);
        Assert.Equal(row.GetProperty("startingCount").GetInt32(), starting.Count); Assert.Equal(row.GetProperty("startingApplicationSame").GetBoolean(), ReferenceEquals(application, Assert.Single(starting).Application));
        Assert.Equal(row.GetProperty("name").GetString(), command.Definition.Name);
        Assert.Equal(row.GetProperty("aliases").EnumerateArray().Select(value => value.GetString()), command.Aliases);
        Assert.Equal(row.GetProperty("registeredNames").EnumerateArray().Select(value => value.GetString()), application.All().Where(pair => pair.Value.GetType() == type).Select(pair => pair.Key));
        var framework = Assert.IsAssignableFrom<Command>(command); Assert.Same(services, framework.Services); Assert.Same(application, framework.Application);
        if (row.GetProperty("aliasError").ValueKind != JsonValueKind.Null)
            Assert.Equal(row.GetProperty("aliasError").GetProperty("message").GetString(), Assert.Throws<CommandNotFoundException>(() => application.Get("command-alias")).Message);
        else Assert.Equal(row.GetProperty("aliasSame").GetBoolean(), ReferenceEquals(command, application.Get("command-alias")));
    }

    public static IEnumerable<object[]> GlobalBindings()
    {
        using var fixture = Fixture(); var index = 0; foreach (var row in fixture.RootElement.GetProperty("globalBindings").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(GlobalBindings))]
    public void GlobalAndNegatedOptionsMatchNativeArgvAndStructuredBinding(int index, string reference)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider(); using var application = new ConsoleApplication(services);
        CommandInput Bind() => row.GetProperty("kind").GetString() == "argv" ? CommandInputBinder.Bind(application.Definition, row.GetProperty("input").EnumerateArray().Select(value => value.GetString()!)) : CommandInputBinder.BindValues(application.Definition, Map(row.GetProperty("input")));
        if (row.GetProperty("error").ValueKind != JsonValueKind.Null)
        {
            Assert.Equal(row.GetProperty("error").GetProperty("message").GetString(), Assert.Throws<CommandInputException>(Bind).Message); return;
        }
        var input = Bind(); Equal(row.GetProperty("arguments"), input.Arguments()); Equal(row.GetProperty("options"), input.Options());
        var command = new Command(); command.SetInput(input);
        Equal(row.GetProperty("positive"), command.Option("ansi")); Equal(row.GetProperty("negative"), command.Option("no-ansi"));
        Assert.Equal(row.GetProperty("hasNegative").GetBoolean(), command.HasOption("no-ansi"));
    }

    public static IEnumerable<object[]> NegatablePolicies()
    {
        using var fixture = Fixture(); var index = 0; foreach (var row in fixture.RootElement.GetProperty("negatablePolicies").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(NegatablePolicies))]
    public void NegatableConstructorsDefaultsAndCollisionsMatchNative(int index, string reference)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        CommandInput Bind() => CommandInputBinder.Bind(new CommandSignatureDefinition("sample", [], row.GetProperty("definitions").EnumerateArray().Select(value => new CommandOptionDefinition(value.GetProperty("name").GetString()!, acceptsValue: Flag(value, "acceptsValue"), array: Flag(value, "array"), value: value.TryGetProperty("default", out var fallback) ? Decode(fallback) : null, negatable: Flag(value, "negatable")))), []);
        if (row.GetProperty("error").ValueKind != JsonValueKind.Null)
        {
            var error = row.GetProperty("error");
            Exception failure = error.GetProperty("phase").GetString() == "definition" ? Assert.Throws<CommandInputException>(Bind)
                : error.GetProperty("type").GetString() == "InvalidArgumentException" ? Assert.Throws<ArgumentException>(Bind) : Assert.Throws<InvalidOperationException>(Bind);
            Assert.Equal(error.GetProperty("message").GetString(), failure.Message); return;
        }
        Equal(row.GetProperty("options"), Bind().Options());
    }

    [Fact]
    public void ForeignCommandsAndKeyedResolutionRetainTheirOwnContract()
    {
        var foreign = new ForeignCommand();
        using var services = new ServiceCollection().AddKeyedSingleton<IConsoleCommand>("foo", foreign).BuildServiceProvider(); using var application = new ConsoleApplication(services);
        Assert.Same(foreign, application.Resolve("foo")); Assert.Same(foreign, application.Get("foo")); Assert.False(foreign.Executed);
        var framework = new Command("framework"); Assert.Same(framework, application.Add(framework)); Assert.Same(application, framework.Application); Assert.Same(services, framework.Services);
    }

    private static bool Flag(JsonElement value, string key) => value.TryGetProperty(key, out var flag) && flag.GetBoolean();
    private static object? Decode(JsonElement value) => value.ValueKind switch { JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(), _ => value.GetInt64() };
    private static Dictionary<string, object?> Map(JsonElement value) => value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Decode(pair.Value));
    private static void Equal(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), expected.GetRawText() + " != " + JsonSerializer.Serialize(actual));

    [Signature("command-name")] public sealed class NoAliasAttribute : Command { }
    [Signature("command-name", Aliases = ["command-alias"])] public sealed class AliasAttribute : Command { }
    public sealed class NoAliasProperty : Command { protected override string CommandName => "command-name"; }
    public sealed class AliasProperty : Command { protected override string CommandName => "command-name"; protected override IEnumerable<string> CommandAliases => ["command-alias"]; }
    private sealed class ForeignCommand : IConsoleCommand
    {
        public CommandSignatureDefinition Definition { get; } = new("foo", [], []);
        public bool Executed { get; private set; }
        public ValueTask<int> ExecuteAsync(CommandInput input, CommandRunner runner, TextWriter output, TextReader reader, CancellationToken cancellationToken) { Executed = true; return ValueTask.FromResult(0); }
    }
}
