using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.ProcessFixture;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleProcessHelperTests
{
    private sealed class Script(string command, ConsoleProcessOutput[] chunks, int exit) : IConsoleProcess
    {
        public string CommandLine => command;
        public Task<int> RunAsync(Action<ConsoleProcessOutput>? output = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested(); foreach (var chunk in chunks) output?.Invoke(chunk); return Task.FromResult(exit);
        }
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-process-helper.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task ProcessDiagnosticsAndCallbacksMatchPinnedHelper(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var stdout = new StringWriter { NewLine = row.GetProperty("newline").GetString()! }; using var stderr = new StringWriter { NewLine = stdout.NewLine };
        var decorated = row.GetProperty("decorated").GetBoolean(); var verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32();
        using var plain = new OutputStyle(stdout) { Verbosity = verbosity, Formatter = new ConsoleFormatter(decorated, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false) };
        using var channel = new ConsoleOutput(stdout, stderr, verbosity, decorated, new ConsoleFormatter(colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false));
        var chunks = row.GetProperty("chunks").EnumerateArray().Select(chunk => new ConsoleProcessOutput(chunk[0].GetString() == "err" ? ConsoleProcessOutputStream.StandardError : ConsoleProcessOutputStream.StandardOutput, chunk[1].GetString()!)).ToArray();
        var command = new Script(row.GetProperty("command").GetString()!, chunks, row.GetProperty("exit").GetInt32()); var seen = new List<ConsoleProcessOutput>();
        var result = await new ConsoleProcessHelper().RunAsync(row.GetProperty("channel").GetBoolean() ? channel : plain, command, row.GetProperty("error").GetString(), seen.Add, (ConsoleVerbosity)row.GetProperty("threshold").GetInt32());
        Assert.True(row.GetProperty("same").GetBoolean()); Assert.Same(command, result.Command); Assert.Equal(row.GetProperty("seen").EnumerateArray().Select(chunk => new ConsoleProcessOutput(chunk[0].GetString() == "err" ? ConsoleProcessOutputStream.StandardError : ConsoleProcessOutputStream.StandardOutput, chunk[1].GetString()!)), seen);
        Assert.Equal(row.GetProperty("out").GetString(), stdout.ToString()); Assert.Equal(row.GetProperty("err").GetString(), stderr.ToString());
        Assert.Equal(string.Concat(chunks.Where(chunk => chunk.Stream == ConsoleProcessOutputStream.StandardOutput).Select(chunk => chunk.Data)), result.StandardOutput);
        Assert.Equal(string.Concat(chunks.Where(chunk => chunk.Stream == ConsoleProcessOutputStream.StandardError).Select(chunk => chunk.Data)), result.StandardError);
        Assert.Equal(row.GetProperty("exit").GetInt32(), result.ExitCode);
    }

    [Fact]
    public async Task MustRunReturnsSuccessAndPreservesFailedResult()
    {
        var helper = new ConsoleProcessHelper(); var success = await helper.MustRunAsync(TextWriter.Null, new Script("ok", [], 0)); Assert.True(success.IsSuccessful);
        var command = new Script("failed", [new(ConsoleProcessOutputStream.StandardError, "failure")], 252);
        var error = await Assert.ThrowsAsync<ConsoleProcessFailedException>(() => helper.MustRunAsync(TextWriter.Null, command));
        Assert.Same(command, error.Result.Command); Assert.Equal(252, error.Result.ExitCode); Assert.Equal("failure", error.Result.StandardError); Assert.False(error.Result.IsSuccessful);
    }
    private static string RuntimeConfig => Path.Combine(AppContext.BaseDirectory, "LaravelDotnet.Tests.runtimeconfig.json");
    private static ConsoleProcess Command(params string[] arguments) => new("dotnet", new[] { "exec", "--runtimeconfig", RuntimeConfig, typeof(ProcessFixtureMarker).Assembly.Location }.Concat(arguments), timeout: TimeSpan.FromSeconds(20));

    [Fact]
    public async Task RealCommandsKeepLiteralArgumentsAndBothStreamsAcrossReuse()
    {
        const string literal = "literal ;&$(text)\n日本語"; var command = Command("echo", literal, "stderr", "7"); var helper = new ConsoleProcessHelper();
        for (var iteration = 0; iteration < 2; iteration++)
        {
            using var output = new StringWriter(); var seen = new List<ConsoleProcessOutput>();
            var result = await helper.RunAsync(output, command, callback: seen.Add);
            Assert.Equal(7, result.ExitCode); Assert.Equal(literal, result.StandardOutput); Assert.Equal("stderr", result.StandardError); Assert.Equal("", output.ToString()); Assert.NotEmpty(seen);
        }
    }
    [Fact]
    public async Task FloodedStreamsDrainWithoutAUserCallback()
    {
        var result = await new ConsoleProcessHelper().RunAsync(TextWriter.Null, Command("flood"));
        Assert.True(result.IsSuccessful); Assert.Equal(new string('x', 262144), result.StandardOutput); Assert.Equal(new string('y', 262144), result.StandardError);
    }
    [Fact]
    public async Task PreCancellationProducesNoOutputOrChild()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel(); using var output = new StringWriter();
        var command = new ConsoleProcess("this-command-does-not-exist", []);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ConsoleProcessHelper().RunAsync(output, command, cancellationToken: cancellation.Token)); Assert.Equal("", output.ToString());
    }
    [Fact]
    public async Task CancellationKillsAndWaitsForOwnedProcessTree()
    {
        using var cancellation = new CancellationTokenSource(); var ready = new Ready();
        var running = new ConsoleProcessHelper().RunAsync(TextWriter.Null, Command("tree", RuntimeConfig), callback: ready.Observe, cancellationToken: cancellation.Token);
        try
        {
            var ids = await ready.Ids.Task.WaitAsync(TimeSpan.FromSeconds(10)); cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running); AssertStopped(ids);
        }
        finally { cancellation.Cancel(); try { await running; } catch (OperationCanceledException) { } }
    }
    [Fact]
    public async Task CallbackTimeoutExceptionIsPreservedAndOwnedChildIsStopped()
    {
        var ready = new Ready(); var error = new TimeoutException("caller failure");
        var running = new ConsoleProcessHelper().RunAsync(TextWriter.Null, Command("tree", RuntimeConfig), callback: chunk => { ready.Observe(chunk); if (ready.Ids.Task.IsCompleted) throw error; });
        var ids = await ready.Ids.Task.WaitAsync(TimeSpan.FromSeconds(10)); Assert.Same(error, await Assert.ThrowsAsync<TimeoutException>(() => running)); AssertStopped(ids);
    }
    [Fact]
    public async Task DeadlineUsesConsoleDiagnosticAndWaitsForOwnedTree()
    {
        var ready = new Ready(); var command = new ConsoleProcess("dotnet", new[] { "exec", "--runtimeconfig", RuntimeConfig, typeof(ProcessFixtureMarker).Assembly.Location, "tree", RuntimeConfig }, timeout: TimeSpan.FromSeconds(5));
        var running = new ConsoleProcessHelper().RunAsync(TextWriter.Null, command, callback: ready.Observe);
        var ids = await ready.Ids.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("The console process exceeded its process timeout.", (await Assert.ThrowsAsync<TimeoutException>(() => running)).Message); AssertStopped(ids);
    }
    private static void AssertStopped(IEnumerable<int> ids)
    {
        foreach (var id in ids)
        {
            try { using var process = Process.GetProcessById(id); Assert.True(process.HasExited || process.WaitForExit(2000), "Owned process remained alive: " + id); }
            catch (ArgumentException) { }
        }
    }
    private sealed class Ready
    {
        private readonly StringBuilder text = new();
        public TaskCompletionSource<int[]> Ids { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Observe(ConsoleProcessOutput output)
        {
            if (output.Stream != ConsoleProcessOutputStream.StandardOutput) return; text.Append(output.Data);
            foreach (var line in text.ToString().Split('\n'))
            {
                if (!line.StartsWith("tree:", StringComparison.Ordinal)) continue; var parts = line.Trim().Split(':');
                if (parts.Length == 3 && int.TryParse(parts[1], out var parent) && int.TryParse(parts[2], out var child)) Ids.TrySetResult([parent, child]);
            }
        }
    }
}
