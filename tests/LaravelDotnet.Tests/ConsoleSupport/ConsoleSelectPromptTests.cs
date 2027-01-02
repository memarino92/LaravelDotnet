using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleSelectPromptTests
{
    public static IEnumerable<object[]> OriginalCases() => Rows("original");
    public static IEnumerable<object[]> RuntimeCases() => Rows("runtime").Select((row, index) => new object[] { index, row[0] });
    private static IEnumerable<object[]> Rows(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-select-prompts.json")));
        foreach (var row in fixture.RootElement.GetProperty(name).EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(RuntimeCases))]
    public async Task DefaultsNoneKeysAndExhaustedReadersMatchNative(int index, string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var reader = new BoundedPromptReader(row.GetProperty("feed").GetString()!); using var writer = new StringWriter();
        var command = new EnvironmentCommand(row.TryGetProperty("testing", out var testing) && testing.GetBoolean()); command.SetInput(new CommandInput { IsInteractive = row.GetProperty("interactive").GetBoolean() }); command.SetReader(reader); command.SetOutput(writer);
        object? result = null;
        var error = await Record.ExceptionAsync(async () => { result = await Select(command, row); });
        Assert.Equal(row.GetProperty("error").GetString(), error?.Message);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("result").GetRawText()), JsonSerializer.SerializeToNode(result)), $"Native case {index}: {reference}");
        Assert.Equal(row.GetProperty("remaining").GetString(), reader.ReadToEnd());
        Assert.Equal(row.GetProperty("finalInteractive").GetBoolean(), command.Input().IsInteractive);
    }
    private static string Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
    [Theory, MemberData(nameof(OriginalCases))]
    public async Task AllOriginalSelectAndMultiselectProviderCasesMatchNative(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var reader = new StringReader(row.GetProperty("answer").GetString() + "\n"); using var writer = new StringWriter();
        var command = new Command(); command.SetReader(reader); command.SetOutput(writer);
        var result = await Select(command, row);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("result").GetRawText()), JsonSerializer.SerializeToNode(result)));
    }
    private static object Key(JsonElement value) => value.ValueKind == JsonValueKind.Number ? value.GetInt64() : value.GetString()!;
    private sealed class EnvironmentCommand(bool testing) : Command { protected override bool IsTestingPromptEnvironment => testing; }
    [Fact]
    public async Task TypedSelectionsKeepLabelsPositionsAndSnapshotOptionsAcrossAsyncReads()
    {
        var options = new Dictionary<int, string> { [1] = "A", [2] = "B" };
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10)); using var reader = new WaitingSelectionReader(); using var output = new StringWriter();
        var command = new Command(); command.SetReader(reader); command.SetOutput(output);
        var pending = command.SelectAsync("Pick", options, cancellationToken: cancellation.Token).AsTask();
        try
        {
            await reader.Started.Task.WaitAsync(cancellation.Token); options[2] = "changed"; reader.Answer.TrySetResult("B");
            var selected = await pending; Assert.Equal(2, selected.Key); Assert.Equal("B", selected.Label); Assert.Equal(0, selected.SelectionIndex);
        }
        finally { cancellation.Cancel(); try { await pending; } catch (OperationCanceledException) { } }
        using var multipleReader = new StringReader("None,A\n"); command.SetReader(multipleReader);
        var multiple = await command.MultiSelectAsync("Pick", new Dictionary<string, string> { ["a"] = "A", ["b"] = "B" });
        var entry = Assert.Single(multiple); Assert.Equal("a", entry.Key); Assert.Equal("A", entry.Label); Assert.Equal(1, entry.SelectionIndex);
        output.Write("still open"); Assert.EndsWith("still open", output.ToString());
        command.Input().IsInteractive = false;
        Assert.Equal(2, (await command.SelectAsync("Pick", options, fallback: 2)).Key);
    }
    [Fact]
    public async Task HostTestingEnvironmentUsesTheNativeFallbackWithoutAnInjectedNoneOption()
    {
        using var services = new ServiceCollection().AddSingleton<IHostEnvironment>(new TestingHost()).BuildServiceProvider();
        await using var app = new ConsoleApplication(services) { ShellVerbosity = 0 }; app.Add(new HostPrompt()); using var reader = new BoundedPromptReader("\n");
        var error = await Assert.ThrowsAsync<ArgumentException>(() => app.CallAsync("host-prompt", input: reader).AsTask());
        Assert.Equal("Value \"\" is invalid", error.Message); Assert.Null(app.CommandChain);
    }
    private sealed class HostPrompt : Command
    {
        protected override string Signature => "host-prompt";
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken) { await MultiSelectAsync("Pick", new[] { "a", "b" }); return 0; }
    }
    private sealed class TestingHost : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
    private sealed class WaitingSelectionReader : TextReader
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<string?> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken) { Started.TrySetResult(); return new(Answer.Task.WaitAsync(cancellationToken)); }
    }
    private sealed class BoundedPromptReader(string value) : StringReader(value)
    {
        private bool ended;
        public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ended) throw new InvalidOperationException("The prompt retried an exhausted reader.");
            var answer = base.ReadLine(); ended = answer is null; return ValueTask.FromResult(answer);
        }
    }
    private static async Task<object?> Select(Command command, JsonElement row)
    {
        var options = row.GetProperty("options"); var fallback = row.GetProperty("default");
        var mode = row.GetProperty("mode").GetString();
        if (mode is "ask" or "choice" or "choices")
            return mode switch
            {
                "ask" => await command.AskAsync("Test", fallback.GetString()),
                "choice" => await command.ChoiceAsync("Test", ["yes", "no"], fallback.GetString()),
                _ => await command.ChoicesAsync("Test", ["yes", "no"], fallback.GetString()),
            };
        if (options.ValueKind == JsonValueKind.Array)
        {
            var labels = options.EnumerateArray().Select(item => item.GetString()!).ToArray();
            return row.GetProperty("mode").GetString() == "multiple"
                ? await command.MultiSelectAsync("Test", labels, fallback.ValueKind == JsonValueKind.Null ? null : fallback.EnumerateArray().Select(Text).ToArray(), row.GetProperty("required").GetBoolean())
                : await command.SelectAsync("Test", labels, fallback.GetString());
        }
        var map = options.EnumerateObject().ToDictionary(pair => Arr.TryNumericKey(pair.Name, out var numeric) ? (object)numeric : pair.Name, pair => pair.Value.GetString()!);
        if (row.GetProperty("mode").GetString() == "multiple")
        {
            var selections = await command.MultiSelectAsync("Test", map, fallback.ValueKind == JsonValueKind.Null ? null : fallback.EnumerateArray().Select(Key).ToArray(), row.GetProperty("required").GetBoolean());
            return selections.Select(entry => entry.SelectionIndex).SequenceEqual(Enumerable.Range(0, selections.Count))
                ? selections.Select(entry => entry.Key).ToArray()
                : selections.ToDictionary(entry => entry.SelectionIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), entry => entry.Key);
        }
        var selected = fallback.ValueKind == JsonValueKind.Null ? await command.SelectAsync("Test", map) : await command.SelectAsync("Test", map, fallback: Key(fallback));
        return selected.Key;
    }
}
