using System.Diagnostics;
using System.Text;
using LaravelDotnet.ProcessFixture;
using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueListenerProcessTests
{
    private static string RuntimeConfig => Path.Combine(AppContext.BaseDirectory, "LaravelDotnet.Tests.runtimeconfig.json");
    private static QueueListenerProcess Process(TimeSpan? timeout, params string[] arguments) => new("dotnet",
        new[] { "exec", "--runtimeconfig", RuntimeConfig, typeof(ProcessFixtureMarker).Assembly.Location }.Concat(arguments), Environment.CurrentDirectory, timeout);

    [Fact]
    public async Task RealProcessPreservesArgumentsStreamsAndNonzeroExitAndCanRunAgain()
    {
        var process = Process(TimeSpan.FromSeconds(10), "echo", "literal ;&$(text)\n日本語", "stderr", "7");
        for (var iteration = 0; iteration < 2; iteration++)
        {
            var stdout = new StringBuilder(); var stderr = new StringBuilder();
            Assert.Equal(7, await process.RunAsync(output => (output.Stream == QueueListenerOutputStream.StandardOutput ? stdout : stderr).Append(output.Data)));
            Assert.Equal("literal ;&$(text)\n日本語", stdout.ToString()); Assert.Equal("stderr", stderr.ToString());
        }
    }
    [Fact]
    public async Task BothStreamsDrainWithoutAnOutputHandler()
        => Assert.Equal(0, await Process(TimeSpan.FromSeconds(10), "flood").RunAsync());
    [Fact]
    public async Task CancellationKillsAndWaitsForTheOwnedChild()
    {
        using var cancellation = new CancellationTokenSource(); var ready = new Ready();
        var running = Process(TimeSpan.FromSeconds(10), "sleep").RunAsync(ready.Observe, cancellation.Token);
        try
        {
            var ids = await ready.Ids.Task.WaitAsync(TimeSpan.FromSeconds(5)); cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running); AssertStopped(ids);
        }
        finally { cancellation.Cancel(); try { await running; } catch (OperationCanceledException) { } }
    }
    [Fact]
    public async Task TimeoutKillsAndWaitsForTheOwnedProcessTree()
    {
        var ready = new Ready(tree: true); var running = Process(TimeSpan.FromSeconds(3), "tree", RuntimeConfig).RunAsync(ready.Observe);
        var ids = await ready.Ids.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<TimeoutException>(() => running); AssertStopped(ids);
    }
    [Fact]
    public async Task OutputHandlerFailureKillsTheWorkerAndPropagatesTheOriginalError()
    {
        var ready = new Ready(); var error = new InvalidOperationException("output failed");
        var running = Process(TimeSpan.FromSeconds(10), "sleep").RunAsync(output => { ready.Observe(output); if (ready.Ids.Task.IsCompleted) throw error; });
        var ids = await ready.Ids.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => running)); AssertStopped(ids);
    }
    [Fact]
    public async Task PreCancelledRunsDoNotStartTheCommand()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var process = new QueueListenerProcess("this-command-does-not-exist", [], Environment.CurrentDirectory);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => process.RunAsync(cancellationToken: cancellation.Token));
    }
    [Fact]
    public async Task MissingExecutablePropagatesStartupFailure()
    {
        var process = new QueueListenerProcess("this-command-does-not-exist", [], Environment.CurrentDirectory);
        await Assert.ThrowsAsync<System.ComponentModel.Win32Exception>(() => process.RunAsync());
    }
    private static void AssertStopped(IEnumerable<int> ids)
    {
        foreach (var id in ids)
        {
            try { using var process = System.Diagnostics.Process.GetProcessById(id); Assert.True(process.HasExited || process.WaitForExit(2000), "Owned worker remained alive: " + id); }
            catch (ArgumentException) { }
        }
    }
    private sealed class Ready(bool tree = false)
    {
        private readonly StringBuilder text = new();
        public TaskCompletionSource<int[]> Ids { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Observe(QueueListenerOutput output)
        {
            if (output.Stream != QueueListenerOutputStream.StandardOutput) return;
            text.Append(output.Data);
            foreach (var line in text.ToString().Split('\n'))
            {
                if (line.StartsWith("tree:", StringComparison.Ordinal)) { var parts = line.Trim().Split(':'); if (parts.Length == 3 && int.TryParse(parts[1], out var parent) && int.TryParse(parts[2], out var child)) Ids.TrySetResult([parent, child]); }
                else if (!tree && line.StartsWith("ready:", StringComparison.Ordinal) && int.TryParse(line.Trim()[6..], out var id)) Ids.TrySetResult([id]);
            }
        }
    }
}
