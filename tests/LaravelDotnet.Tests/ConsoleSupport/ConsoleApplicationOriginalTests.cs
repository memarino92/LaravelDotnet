using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.Tests.ConsoleSupport.DiscoveryFixtures;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleApplicationOriginalTests
{
    public static IEnumerable<object[]> Methods()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        foreach (var value in fixture.RootElement.GetProperty("integrationMethods").EnumerateArray()) yield return [value.GetString()!];
    }
    [Theory, MemberData(nameof(Methods))]
    public async Task EveryOriginalApplicationMethodHasAnEndToEndCounterpart(string source)
    {
        var foreign = new ForeignCommand();
        using var services = new ServiceCollection().AddKeyedSingleton<IConsoleCommand>("foo", foreign).AddLaravelConsole().BuildServiceProvider();
        await using var scope = services.CreateAsyncScope(); var application = scope.ServiceProvider.GetRequiredService<ConsoleApplication>();
        switch (source)
        {
            case "testAddSetsLaravelInstance":
                var framework = new Command("framework"); Assert.Same(framework, application.Add(framework)); Assert.Same(scope.ServiceProvider, framework.Services); Assert.Same(application, framework.Application); break;
            case "testLaravelNotSetOnSymfonyCommands": Assert.Same(foreign, application.Add(foreign)); Assert.Same(foreign, application.Get("foo")); break;
            case "testResolveAddsCommandViaApplicationResolution": Assert.Same(foreign, application.Resolve("foo")); Assert.Same(foreign, application.Get("foo")); break;
            case "testResolvingCommandsWithAliasViaAttribute": CheckAlias(typeof(ConsoleApplicationRegistrationTests.AliasAttribute), true); break;
            case "testResolvingCommandsWithAliasViaProperty": CheckAlias(typeof(ConsoleApplicationRegistrationTests.AliasProperty), true); break;
            case "testResolvingCommandsWithNoAliasViaAttribute": CheckAlias(typeof(ConsoleApplicationRegistrationTests.NoAliasAttribute), false); break;
            case "testResolvingCommandsWithNoAliasViaProperty": CheckAlias(typeof(ConsoleApplicationRegistrationTests.NoAliasProperty), false); break;
            case "testCallFullyStringCommandLine":
                var first = await application.CallAsync("help", new Dictionary<string, object?> { ["--raw"] = true, ["--format"] = "txt", ["--no-interaction"] = true, ["--env"] = "testing" });
                var output = application.Output(); Assert.Contains("Description:\n", output); Assert.Contains("Display help for a command", output);
                Assert.Equal(first, await application.CallAsync("help --raw --format=txt --no-interaction --env=testing")); Assert.Equal(output, application.Output()); break;
            case "testCommandInputPromptsWhenRequiredArgumentIsMissing":
                var missing = new ScalarPromptCommand(); application.Add(missing); Assert.Equal(0, await application.CallAsync(missing.Name!)); Assert.True(missing.Prompted); Assert.Equal("foo", missing.Argument("name")); break;
            case "testCommandInputDoesntPromptWhenRequiredArgumentIsPassed":
                var supplied = new ScalarPromptCommand(); application.Add(supplied); Assert.Equal(0, await application.CallAsync(supplied.Name!, new Dictionary<string, object?> { ["name"] = "foo" })); Assert.False(supplied.Prompted); Assert.Equal("foo", supplied.Argument("name")); break;
            case "testCommandInputPromptsWhenRequiredArgumentsAreMissing":
                var missingArray = new ArrayPromptCommand(); application.Add(missingArray); Assert.Equal(0, await application.CallAsync(missingArray.Name!)); Assert.True(missingArray.Prompted); Assert.Equal(new object?[] { "foo" }, missingArray.Input().Array("names").Values); break;
            case "testCommandInputDoesntPromptWhenRequiredArgumentsArePassed":
                var suppliedArray = new ArrayPromptCommand(); application.Add(suppliedArray); Assert.Equal(0, await application.CallAsync(suppliedArray.Name!, new Dictionary<string, object?> { ["names"] = new[] { "foo", "bar", "baz" } })); Assert.False(suppliedArray.Prompted); Assert.Equal(new object?[] { "foo", "bar", "baz" }, suppliedArray.Input().Array("names").Values); break;
            case "testCallMethodCanCallArtisanCommandUsingCommandClassObject":
                var instance = new ScalarPromptCommand(); application.Add(instance); Assert.Equal(0, await application.CallAsync(instance)); Assert.True(instance.Prompted); Assert.Equal("foo", instance.Argument("name")); break;
            case "testLoadIgnoresTestFiles":
                application.Discover(typeof(ExampleCommand).Assembly, typeof(ExampleCommand).Namespace);
                var commands = application.All().Values.Select(value => value.GetType()).ToArray();
                Assert.Contains(typeof(ExampleCommand), commands); Assert.Contains(typeof(ExampleCommandTest), commands); Assert.DoesNotContain(typeof(ExampleCommandUnitTest), commands);
                Assert.Equal(0, await application.CallAsync("example")); Assert.Equal(0, await application.CallAsync("example-test")); break;
            default: throw new InvalidOperationException("Missing original application counterpart: " + source);
        }
        void CheckAlias(Type type, bool alias)
        {
            application.Resolve(type); var command = application.Get("command-name"); Assert.Equal(type, command.GetType()); Assert.Contains("command-name", application.All().Keys);
            if (alias) { Assert.Same(command, application.Get("command-alias")); Assert.Contains("command-alias", application.All().Keys); }
            else { Assert.Throws<CommandNotFoundException>(() => application.Get("command-alias")); Assert.DoesNotContain("command-alias", application.All().Keys); }
        }
    }
    public class ScalarPromptCommand : Command, IPromptsForMissingInput
    {
        public bool Prompted { get; private set; }
        protected override string Signature => "fake-command-for-testing {name : An argument}";
        protected override ValueTask<object?> PromptForMissingArgumentAsync(CommandArgumentDefinition argument, CancellationToken cancellationToken) { Prompted = true; return ValueTask.FromResult<object?>("foo"); }
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }
    public sealed class ArrayPromptCommand : ScalarPromptCommand
    { protected override string Signature => "fake-command-for-testing-array {names* : An array argument}"; }
    private sealed class ForeignCommand : IConsoleCommand
    {
        public CommandSignatureDefinition Definition { get; } = new("foo", [], []);
        public ValueTask<int> ExecuteAsync(CommandInput input, CommandRunner runner, TextWriter output, TextReader reader, CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }
}
