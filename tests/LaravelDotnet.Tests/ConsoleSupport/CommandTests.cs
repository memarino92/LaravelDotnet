using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.ConsoleSupport.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandTests
{
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-command.json")));
    public static IEnumerable<object[]> OriginalMethods()
    {
        using var fixture = Fixture();
        foreach (var method in fixture.RootElement.GetProperty("integrationMethods").EnumerateArray()) yield return [method.GetString()!];
    }

    [Theory, MemberData(nameof(OriginalMethods))]
    public async Task OriginalCommandContracts(string source)
    {
        using var services = new ServiceCollection().AddLaravelConsole().AddSingleton<Trace>().AddScoped<Marker>()
            .AddLaravelCommand<ParentCommand>().AddScoped<ChildCommand>(provider =>
            {
                provider.GetRequiredService<Trace>().Calls.Add("resolve-child");
                return new ChildCommand(provider.GetRequiredService<Trace>(), provider.GetRequiredService<Marker>());
            }).BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = services.CreateScope(); var runner = scope.ServiceProvider.GetRequiredService<CommandRunner>();
        var output = new StringWriter(CultureInfo.InvariantCulture);
        switch (source)
        {
            case "testCallingClassCommandResolveCommandViaApplicationResolution":
                Assert.Equal(7, await runner.RunAsync<ParentCommand>([], output));
                Assert.Equal(new[] { "parent", "resolve-child", "child" }, services.GetRequiredService<Trace>().Calls);
                Assert.Same(scope.ServiceProvider.GetRequiredService<Marker>(), services.GetRequiredService<Trace>().Marker);
                Assert.Equal("child" + Environment.NewLine, output.ToString());
                break;
            case "testGettingCommandArgumentsAndOptionsByClass":
                var manual = new ManualCommand();
                Assert.Equal(0, await runner.RunValuesAsync(manual, new Dictionary<string, object?> { ["argument-one"] = "test-first-argument", ["argument-two"] = "test-second-argument", ["--option-one"] = "test-first-option", ["--option-two"] = "test-second-option" }));
                Assert.Equal("test-first-argument", manual.Argument("argument-one"));
                Assert.Equal("test-second-argument", manual.Argument("argument-two"));
                Assert.Equal("third-argument-default", manual.Argument("argument-three"));
                Assert.Equal("test-first-option", manual.Option("option-one"));
                Assert.Equal("test-second-option", manual.Option("option-two"));
                Assert.Equal("third-option-default", manual.Option("option-three"));
                break;
            case "testGettingCommandInputAsFluentData":
                var fluent = new FluentInputCommand();
                await runner.RunValuesAsync(fluent, new Dictionary<string, object?> { ["type"] = "foo", ["when"] = "2026-06-26", ["role"] = "admin", ["--limit"] = "5", ["--role"] = "user" });
                Assert.Equal(InputType.Foo, fluent.Input().Enum<InputType>("type"));
                Assert.Equal("2026-06-26", fluent.Input().Date("when")!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                Assert.Equal(5, fluent.Input().Integer("limit"));
                Assert.Equal("admin", fluent.Input().All()["role"]);
                Assert.Equal("admin", fluent.Input("role"));
                Assert.Equal("fallback", fluent.Input("missing", "fallback"));
                Assert.Equal("admin", fluent.Input().String("role").ToString());
                Assert.Equal("admin", fluent.Input().Arguments()["role"]);
                Assert.Equal("user", fluent.Input().Options()["role"]);
                break;
            case "testTheInputSetterOverwrite":
                var replaced = new Command(); replaced.SetInput(new(new Dictionary<string, object?> { ["foo"] = "old" })); replaced.SetInput(new());
                Assert.False(replaced.HasArgument("foo")); break;
            case "testTheOutputSetterOverwrite":
                var command = new Command(); command.SetOutput(output); command.Info("foo");
                using (var fixture = Fixture()) Assert.Equal(fixture.RootElement.GetProperty("plainInfo").GetString(), output.ToString().Replace("\r\n", "\n", StringComparison.Ordinal)); break;
            case "testSetHidden":
                var visible = new Command(); Assert.False(visible.IsHidden); Assert.Same(visible, visible.SetHidden()); Assert.True(visible.IsHidden); break;
            case "testHiddenProperty":
                var hidden = new HiddenPropertyCommand(); Assert.True(hidden.IsHidden); hidden.SetHidden(false); Assert.False(hidden.IsHidden); break;
            case "testAliasesProperty": Assert.Equal(new[] { "bar:baz", "baz:qux" }, new AliasesPropertyCommand().Aliases); break;
            case "testChoiceIsSingleSelectByDefault":
                var single = new Command(); single.SetReader(new StringReader("yes\n")); single.SetOutput(output);
                Assert.Equal("yes", await single.ChoiceAsync("Do you need further help?", ["yes", "no"])); break;
            case "testChoiceWithMultiselect":
                var multiple = new Command(); multiple.SetReader(new StringReader("option-1,option-2\n")); multiple.SetOutput(output);
                Assert.Equal(new[] { "option-1", "option-2" }, await multiple.ChoicesAsync("Select all that apply.", ["option-1", "option-2", "option-3"])); break;
            case "testSignatureAttributeCanSetAliases":
                Assert.Equal("foo:bar", new SignatureWithAliasesCommand().Name); Assert.Equal(new[] { "bar:baz", "baz:qux" }, new SignatureWithAliasesCommand().Aliases); break;
            case "testAliasesAttributeCanSetAliases":
                Assert.Equal("foo:bar", new AliasesAttributeCommand().Name); Assert.Equal(new[] { "bar:baz", "baz:qux" }, new AliasesAttributeCommand().Aliases); break;
            case "testAliasesAttributeOverridesSignatureAliases":
                Assert.Equal("foo:bar", new AliasesAttributeOverridesSignatureCommand().Name); Assert.Equal(new[] { "override:alias" }, new AliasesAttributeOverridesSignatureCommand().Aliases); break;
            case "testHiddenAttributeHidesCommand": Assert.True(new HiddenCommand().IsHidden); break;
            case "testHelpAttributeCanSetHelp": Assert.Equal("Extended help text.", new HelpCommand().Help); break;
            case "testUsageAttributeCanSetUsages": Assert.Equal(new[] { "foo:bar 1", "foo:bar 1 --force" }, new UsageCommand().Usages); break;
            default: throw new InvalidOperationException("Missing original command counterpart: " + source);
        }
    }

    public static IEnumerable<object[]> MetadataCases()
    {
        using var fixture = Fixture(); foreach (var row in fixture.RootElement.GetProperty("metadata").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(MetadataCases))]
    public void NativeMetadataAndManualDefinitions(string source, string reference)
    {
        Command command = source switch
        {
            "base-command" or "testCallingClassCommandResolveCommandViaApplicationResolution" or "testSetHidden" => new Command(),
            "SignatureWithAliasesCommand" => new SignatureWithAliasesCommand(), "HiddenCommand" => new HiddenCommand(),
            "HelpCommand" => new HelpCommand(), "UsageCommand" => new UsageCommand(),
            "AliasesAttributeCommand" => new AliasesAttributeCommand(), "AliasesAttributeOverridesSignatureCommand" => new AliasesAttributeOverridesSignatureCommand(),
            "testGettingCommandArgumentsAndOptionsByClass" => new ManualCommand(), "testGettingCommandInputAsFluentData" => new FluentInputCommand(),
            "testHiddenProperty" => new HiddenPropertyCommand(), "testAliasesProperty" => new AliasesPropertyCommand(),
            _ => throw new InvalidOperationException(source)
        };
        var actual = new { source, name = command.Name, aliases = command.Aliases, hidden = command.IsHidden, description = command.Description, help = command.Help, usages = command.Usages,
            arguments = command.Definition.Arguments.Select(value => new { name = value.Name, required = value.IsRequired, array = value.IsArray, description = value.Description, @default = value.DefaultValue }),
            options = command.Definition.Options.Select(value => new { name = value.Name, shortcut = value.Shortcut, acceptValue = value.AcceptsValue, valueRequired = value.IsValueRequired, valueOptional = value.IsValueOptional, array = value.IsArray, negatable = value.IsNegatable, description = value.Description, @default = value.DefaultValue }) };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(reference), JsonSerializer.SerializeToNode(actual)), source + ": " + JsonSerializer.Serialize(actual));
    }

    public static IEnumerable<object[]> RequiredOptions()
    {
        using var fixture = Fixture(); var index = 0; foreach (var row in fixture.RootElement.GetProperty("manualBindings").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(RequiredOptions))]
    public void RequiredValueOptionsMatchNativeBindings(int index, string reference)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        var tokens = row.GetProperty("tokens").EnumerateArray().Select(value => value.GetString()!).ToArray();
        if (row.GetProperty("error").ValueKind != JsonValueKind.Null)
        {
            var failure = Assert.Throws<CommandInputException>(() => CommandInputBinder.Bind(new ManualCommand().Definition, tokens));
            Assert.Equal(row.GetProperty("error").GetProperty("message").GetString(), failure.Message); return;
        }
        var input = CommandInputBinder.Bind(new ManualCommand().Definition, tokens);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("arguments").GetRawText()), JsonSerializer.SerializeToNode(input.Arguments())));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("options").GetRawText()), JsonSerializer.SerializeToNode(input.Options())));
    }

    public static IEnumerable<object[]> ChoicePolicies()
    {
        using var fixture = Fixture(); var index = 0; foreach (var row in fixture.RootElement.GetProperty("choices").EnumerateArray()) yield return [index++, row.GetRawText()];
    }

    public static IEnumerable<object[]> DefinitionDefaults()
    {
        using var fixture = Fixture(); var index = 0; foreach (var row in fixture.RootElement.GetProperty("definitionDefaults").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(DefinitionDefaults))]
    public void PublicDefinitionConstructorsMatchNativePolicies(int index, string reference)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement; var input = row.GetProperty("input");
        object? Decode(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetInt64(), JsonValueKind.Array => value.EnumerateArray().Select(Decode).ToArray(),
            _ => value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Decode(pair.Value))
        };
        object Invoke() => input.GetProperty("kind").GetString() == "argument"
            ? new CommandArgumentDefinition(input.GetProperty("name").GetString()!, input.GetProperty("required").GetBoolean(), input.GetProperty("array").GetBoolean(), value: Decode(input.GetProperty("default")))
            : new CommandOptionDefinition(input.GetProperty("name").GetString()!, input.GetProperty("shortcut").GetString(), input.GetProperty("acceptsValue").GetBoolean(), input.GetProperty("array").GetBoolean(), value: Decode(input.GetProperty("default")), valueRequired: input.GetProperty("valueRequired").GetBoolean());
        if (row.GetProperty("error").ValueKind != JsonValueKind.Null)
        {
            var error = row.GetProperty("error");
            Exception failure = error.GetProperty("type").GetString() == "InvalidArgumentException" ? Assert.Throws<ArgumentException>(Invoke) : Assert.Throws<InvalidOperationException>(Invoke);
            Assert.Equal(error.GetProperty("message").GetString(), failure.Message); return;
        }
        var definition = Invoke();
        var name = definition is CommandArgumentDefinition argument ? argument.Name : ((CommandOptionDefinition)definition).Name;
        var value = definition is CommandArgumentDefinition arg ? arg.DefaultValue : ((CommandOptionDefinition)definition).DefaultValue;
        Assert.Equal(row.GetProperty("name").GetString(), name);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("default").GetRawText()), JsonSerializer.SerializeToNode(value)));
        if (definition is CommandOptionDefinition option) Assert.Equal(row.GetProperty("shortcut").GetString(), option.Shortcut);
    }

    public static IEnumerable<object[]> Prompts()
    {
        using var fixture = Fixture(); var index = 0; foreach (var row in fixture.RootElement.GetProperty("prompts").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Prompts))]
    public async Task InteractiveChoicesMatchNativePrefedQuestions(int index, string reference)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        var command = new Command(); command.SetReader(new StringReader(row.GetProperty("input").GetString()!)); command.SetOutput(new StringWriter(CultureInfo.InvariantCulture));
        var fallback = row.GetProperty("fallback").GetString(); var attempts = row.GetProperty("attempts").ValueKind == JsonValueKind.Null ? (int?)null : row.GetProperty("attempts").GetInt32();
        async Task<object?> Invoke() => row.GetProperty("multiple").GetBoolean() ? await command.ChoicesAsync("Choose", ["yes", "no"], fallback, attempts) : await command.ChoiceAsync("Choose", ["yes", "no"], fallback, attempts);
        if (row.GetProperty("error").ValueKind != JsonValueKind.Null)
        {
            var error = row.GetProperty("error");
            Exception failure = error.GetProperty("type").GetString() == "InvalidArgumentException" ? await Assert.ThrowsAsync<ArgumentException>(Invoke) : await Assert.ThrowsAsync<InvalidOperationException>(Invoke);
            Assert.Equal(error.GetProperty("message").GetString(), failure.Message); return;
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("result").GetRawText()), JsonSerializer.SerializeToNode(await Invoke())));
    }
    [Theory, MemberData(nameof(ChoicePolicies))]
    public void SelectionPoliciesMatchNativeValidator(int index, string reference)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        var choices = row.GetProperty("choices").EnumerateArray().Select(value => value.GetString()!).ToArray();
        IReadOnlyList<string> Invoke() => Command.ValidateChoices(choices, row.GetProperty("answer").GetString()!, row.GetProperty("multiple").GetBoolean());
        if (row.GetProperty("error").ValueKind != JsonValueKind.Null)
        {
            var failure = Assert.Throws<ArgumentException>(Invoke); Assert.Equal(row.GetProperty("error").GetProperty("message").GetString(), failure.Message); return;
        }
        var values = Invoke();
        if (row.GetProperty("multiple").GetBoolean()) Assert.Equal(row.GetProperty("result").EnumerateArray().Select(value => value.GetString()), values);
        else Assert.Equal(row.GetProperty("result").GetString(), Assert.Single(values));
    }

    public sealed class Trace { public List<string> Calls { get; } = []; public Marker? Marker { get; set; } }
    public sealed class Marker { }
    public sealed class ParentCommand(Trace trace) : Command
    {
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken) { trace.Calls.Add("parent"); return await CallAsync<ChildCommand>(cancellationToken: cancellationToken); }
    }
    public sealed class ChildCommand(Trace trace, Marker marker) : Command
    {
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) { trace.Calls.Add("child"); trace.Marker = marker; Info("child"); return ValueTask.FromResult(7); }
    }
    internal class EmptyCommand : Command { protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) => ValueTask.FromResult(0); }
    internal sealed class ManualCommand : EmptyCommand
    {
        protected override IEnumerable<CommandArgumentDefinition> GetArguments() => [new("argument-one", true, description: "first test argument"), new("argument-two", description: "a second test argument"), new("argument-three", description: "a third test argument", value: "third-argument-default")];
        protected override IEnumerable<CommandOptionDefinition> GetOptions() => [new("option-one", "o", true, description: "first test option"), new("option-two", "t", description: "second test option", valueRequired: true), new("option-three", acceptsValue: true, description: "a third test option", value: "third-option-default")];
    }
    private sealed class FluentInputCommand : EmptyCommand
    {
        protected override IEnumerable<CommandArgumentDefinition> GetArguments() => [new("type", description: "a backed enum argument"), new("when", description: "a date argument"), new("role", description: "a colliding argument")];
        protected override IEnumerable<CommandOptionDefinition> GetOptions() => [new("limit", acceptsValue: true, description: "an integer option"), new("role", acceptsValue: true, description: "a colliding option")];
    }
    private enum InputType { [JsonStringEnumMemberName("foo")] Foo, [JsonStringEnumMemberName("bar")] Bar }
    private sealed class HiddenPropertyCommand : Command { protected override bool CommandHidden => true; }
    private sealed class AliasesPropertyCommand : Command { protected override string CommandName => "foo:bar"; protected override IEnumerable<string> CommandAliases => ["bar:baz", "baz:qux"]; }
    [Signature("foo:bar", Aliases = ["bar:baz", "baz:qux"])] private sealed class SignatureWithAliasesCommand : Command { }
    [Signature("foo:bar"), Hidden] private sealed class HiddenCommand : Command { }
    [Signature("foo:bar"), Help("Extended help text.")] private sealed class HelpCommand : Command { }
    [Signature("foo:bar {user}"), Usage("foo:bar 1"), Usage("foo:bar 1 --force")] private sealed class UsageCommand : Command { }
    [Signature("foo:bar"), Aliases("bar:baz", "baz:qux")] private sealed class AliasesAttributeCommand : Command { }
    [Signature("foo:bar", Aliases = ["ignored:alias"]), Aliases("override:alias")] private sealed class AliasesAttributeOverridesSignatureCommand : Command { }
}
