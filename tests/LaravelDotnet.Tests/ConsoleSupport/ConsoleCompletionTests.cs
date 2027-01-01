using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleCompletionTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        foreach (var row in fixture.RootElement.GetProperty("completionExecutions").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task RealCompletionRequestsMatchNativeShellProtocols(string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider();
        await using var application = new ConsoleApplication(services, version: "testing") { Invocation = "php artisan", Shell = "" };
        application.Add(new ConsoleApplicationInvocationTests.DescriptorCommand());
        application.Add(new MetadataCommand("sample:describe:child", "Child"));
        application.Add(new MetadataCommand("sample:tree", "Tree", aliases: ["other:tree"]));
        application.Add(new MetadataCommand("sample:tree:leaf", "Leaf"));
        application.Add(new MetadataCommand("sample:hidden", "Hidden", hidden: true));
        application.Add(new MetadataCommand("秘密:表示", "Unicode name"));
        var values = new Dictionary<string, object?>();
        if (row.GetProperty("input").ValueKind == JsonValueKind.Object)
            foreach (var property in row.GetProperty("input").EnumerateObject()) values[property.Name] = property.Value.ValueKind == JsonValueKind.Array ? property.Value.EnumerateArray().Select(value => value.GetString()!).ToArray() : property.Value.GetString();
        if (row.GetProperty("error").ValueKind == JsonValueKind.Object)
        {
            var failure = await Assert.ThrowsAsync<CommandInputException>(() => application.CallValuesAsync("_complete", values).AsTask());
            Assert.Equal(row.GetProperty("error").GetProperty("message").GetString(), failure.Message);
        }
        else Assert.Equal(row.GetProperty("status").GetInt32(), await application.CallValuesAsync("_complete", values));
        var actual = application.Output().Replace("\r\n", "\n", StringComparison.Ordinal); var expected = row.GetProperty("output").GetString();
        Assert.True(expected == actual, "Input: " + JsonSerializer.Serialize(values) + "\nExpected: " + JsonSerializer.Serialize(expected) + "\nActual: " + JsonSerializer.Serialize(actual));
    }

    private sealed class MetadataCommand(string name, string description, bool hidden = false, string[]? aliases = null) : IConsoleCommand
    {
        public CommandSignatureDefinition Definition { get; } = new(name, [], []);
        public string Description => description;
        public bool IsHidden => hidden;
        public IReadOnlyList<string> Aliases => aliases ?? [];
        public ValueTask<int> ExecuteAsync(CommandInput input, CommandRunner runner, TextWriter output, TextReader reader, CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }
}
