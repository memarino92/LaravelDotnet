using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.ConsoleSupport.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleApplicationInvocationTests
{
    internal static void RegisterTree(ConsoleApplication application)
    {
        application.Add(new DescriptorCommand());
        application.Add(new ListCommand("sample:describe:child", "Child"));
        application.Add(new ListCommand("sample:tree", "Tree", aliases: ["other:tree"]));
        application.Add(new ListCommand("sample:tree:leaf", "Leaf"));
        application.Add(new ListCommand("sample:hidden", "Hidden", hidden: true));
        application.Add(new ListCommand("秘密:表示", "Unicode name"));
    }
    public static IEnumerable<object[]> ListCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        foreach (var row in fixture.RootElement.GetProperty("listExecutions").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(ListCases))]
    public async Task CommandListsMatchNativeFormatsAndNamespaceSelection(string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider();
        await using var application = new ConsoleApplication(services, version: "testing") { Invocation = "php artisan", Shell = "" };
        application.Add(new DescriptorCommand());
        application.Add(new ListCommand("sample:describe:child", "Child"));
        application.Add(new ListCommand("sample:tree", "Tree", aliases: ["other:tree"]));
        application.Add(new ListCommand("sample:tree:leaf", "Leaf"));
        application.Add(new ListCommand("sample:hidden", "Hidden", hidden: true));
        application.Add(new ListCommand("秘密:表示", "Unicode name"));
        var values = new Dictionary<string, object?> { ["--format"] = row.GetProperty("format").GetString() };
        if (row.GetProperty("namespace").ValueKind == JsonValueKind.String) values["namespace"] = row.GetProperty("namespace").GetString();
        if (row.GetProperty("raw").GetBoolean()) values["--raw"] = true;
        if (row.GetProperty("short").GetBoolean()) values["--short"] = true;
        if (row.GetProperty("error").ValueKind == JsonValueKind.Object)
        {
            var failure = await Assert.ThrowsAsync<NamespaceNotFoundException>(() => application.CallAsync("list", values).AsTask());
            Assert.Equal(row.GetProperty("error").GetProperty("message").GetString(), failure.Message);
            Assert.Equal(row.GetProperty("error").GetProperty("alternatives").EnumerateArray().Select(value => value.GetString()), failure.Alternatives);
            return;
        }
        Assert.Equal(row.GetProperty("status").GetInt32(), await application.CallAsync("list", values));
        Assert.Equal(row.GetProperty("output").GetString(), application.Output().Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    private sealed class ListCommand(string name, string description, bool hidden = false, string[]? aliases = null) : IConsoleCommand
    {
        public CommandSignatureDefinition Definition { get; } = new(name, [], []);
        public string Description => description;
        public bool IsHidden => hidden;
        public IReadOnlyList<string> Aliases => aliases ?? [];
        public ValueTask<int> ExecuteAsync(CommandInput input, CommandRunner runner, TextWriter output, TextReader reader, CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }

    public static IEnumerable<object[]> DescriptorHelpCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        foreach (var row in fixture.RootElement.GetProperty("descriptorHelpExecutions").EnumerateArray()) yield return [row.GetRawText()];
    }

    [Theory, MemberData(nameof(DescriptorHelpCases))]
    public async Task DescriptorHelpMatchesNativeEncodingAndDefinition(string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider();
        await using var application = new ConsoleApplication(services, version: "testing") { Invocation = "php artisan", Shell = "" };
        application.Add(new DescriptorCommand());
        var values = new Dictionary<string, object?> { ["command_name"] = row.GetProperty("command").GetString(), ["--format"] = row.GetProperty("format").GetString() };
        if (row.GetProperty("hidden").GetBoolean()) values["--show-hidden-options"] = true;
        Assert.Equal(row.GetProperty("status").GetInt32(), await application.CallAsync("help", values));
        Assert.Equal(row.GetProperty("output").GetString(), application.Output());
    }

    public sealed class DescriptorCommand : Command
    {
        protected override string CommandName => "sample:describe";
        protected override string CommandDescription => "Unicode café / 日本語 😀\nsecond line";
        protected override string CommandHelp => "Run %command.invocation% with <info>care</info>.";
        protected override IEnumerable<string> CommandAliases => ["sample:alias"];
        protected override IEnumerable<CommandArgumentDefinition> GetArguments() =>
        [new("name", description: "A name\nwith whitespace", value: "café/path", suggestedValues: ["alice", "bob"]), new("tags", array: true, description: "Tags", value: new[] { "one", "日本語" }, suggestedValues: ["red", "blue"])];
        protected override IEnumerable<CommandOptionDefinition> GetOptions() =>
        [new("path", "p", valueRequired: true, description: "A path café / 日本語 ©\nsecond line", value: "C:\\temp/path", completion: (_, suggestions) => suggestions.SuggestPaths().SuggestDirectories().SuggestValue("custom/path", "A custom path")), new("mode", acceptsValue: true, description: "Mode", value: "fast", suggestedValues: ["fast", "safe"]), new("feature", negatable: true, description: "Feature", value: true)];
        public Dictionary<string, object?>? SeenArguments { get; private set; }
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) { SeenArguments = Arguments(); return ValueTask.FromResult(0); }
    }

    public static IEnumerable<object[]> HelpCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        foreach (var row in fixture.RootElement.GetProperty("helpExecutions").EnumerateArray()) yield return [row.GetProperty("raw").GetBoolean(), row.GetRawText()];
    }
    [Theory, MemberData(nameof(HelpCases))]
    public async Task RealHelpOutputAndDestructiveFetchMatchNativeForms(bool raw, string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider(); await using var application = new ConsoleApplication(services, version: "testing") { Invocation = "php artisan", Shell = "" };
        var values = new Dictionary<string, object?> { ["--format"] = "txt", ["--no-interaction"] = true, ["--env"] = "testing" }; if (raw) values["--raw"] = true;
        Assert.Equal(row.GetProperty("status").GetInt32(), await application.CallAsync("help", values));
        Assert.Equal(row.GetProperty("output").GetString(), application.Output().Replace("\r\n", "\n", StringComparison.Ordinal));
        Assert.Equal(row.GetProperty("secondFetch").GetString(), application.Output());
        Assert.Equal(row.GetProperty("lineStatus").GetInt32(), await application.CallAsync("help --format=txt --no-interaction --env=testing" + (raw ? " --raw" : "")));
        Assert.Equal(row.GetProperty("lineOutput").GetString(), application.Output().Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NamedAliasesStructuredAndTokenCallsUseTheRegisteredScopedInstance()
    {
        using var services = new ServiceCollection().AddLaravelCommand<EchoCommand>().BuildServiceProvider(); await using var scope = services.CreateAsyncScope();
        var application = scope.ServiceProvider.GetRequiredService<ConsoleApplication>(); application.Resolve<EchoCommand>();
        var command = Assert.IsType<EchoCommand>(application.Get("echo")); Assert.Same(command, application.Get("say"));
        Assert.Equal(7, await application.CallAsync("say \"Taylor Otwell\"")); Assert.Equal("Taylor Otwell" + Environment.NewLine, application.Output());
        Assert.Equal("echo", command.Argument("command")); Assert.Same(scope.ServiceProvider, command.Services);
        Assert.Equal(7, await application.CallAsync(command, new Dictionary<string, object?> { ["user"] = "typed", ["--flag"] = false })); Assert.Equal("typed" + Environment.NewLine, application.Output()); Assert.False(command.Input().Boolean("flag"));
        Assert.Equal(7, await application.CallTokensAsync("echo", ["tokens"])); Assert.Equal("tokens" + Environment.NewLine, application.Output());
        Assert.Equal(7, await application.CallAsync<EchoCommand>(new Dictionary<string, object?> { ["user"] = "class" })); Assert.Equal("class" + Environment.NewLine, application.Output());
    }

    [Fact]
    public async Task NestedNamedAndClassCallsShareContextWithoutReplacingOuterBuffer()
    {
        using var services = new ServiceCollection().AddLaravelCommand<ParentCommand>().AddLaravelCommand<EchoCommand>().BuildServiceProvider(); await using var scope = services.CreateAsyncScope();
        var application = scope.ServiceProvider.GetRequiredService<ConsoleApplication>(); application.Resolve<ParentCommand>(); application.Resolve<EchoCommand>();
        Assert.Equal(14, await application.CallAsync("parent --no-interaction"));
        Assert.Equal("named" + Environment.NewLine + "class" + Environment.NewLine, application.Output());
        Assert.Equal("", application.Output());
        var child = Assert.IsType<EchoCommand>(application.Get("echo")); Assert.True(child.Input().Boolean("no-interaction"));
        Assert.Equal(7, await application.CallAsync("echo hidden --quiet")); Assert.Equal("", application.Output());
    }

    [Signature("echo {user} {--flag}", Aliases = ["say"])]
    public sealed class EchoCommand : Command
    { protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) { Info((string)Argument("user")!); return ValueTask.FromResult(7); } }
    [Signature("parent")]
    public sealed class ParentCommand : Command
    {
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            var named = await CallAsync("echo", new Dictionary<string, object?> { ["user"] = "named" }, cancellationToken: cancellationToken);
            var typed = await CallAsync<EchoCommand>(["class"], cancellationToken);
            return named + typed;
        }
    }
}
