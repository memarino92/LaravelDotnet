using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueListenerTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-listener.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task OriginalListenerContractsReplay(string source, string expected)
    {
        using var row = JsonDocument.Parse(expected); var trace = new List<object>(); var listener = new ProbeListener(trace, source == "testListenerStopsWhenMemoryIsExceeded");
        if (source is "testRunProcessCallsProcess" or "testListenerStopsWhenMemoryIsExceeded")
        {
            await listener.RunProcessAsync(new RecordingProcess(trace), 1); Equal(row.RootElement.GetProperty("calls"), trace); return;
        }
        var options = new QueueListenerOptions { Backoff = 1, Memory = 2, Timeout = 3, Environment = source.EndsWith("Specified", StringComparison.Ordinal) ? "test" : null };
        var connection = source.Contains("NotSpecified", StringComparison.Ordinal) ? null : "connection";
        var process = listener.MakeProcess(connection, "queue", options); var native = row.RootElement.GetProperty("processes")[0];
        Equal(native.GetProperty("arguments"), new[] { "<php-binary>", "<artisan-binary>" }.Concat(process.Arguments.Skip(1)).ToArray());
        Assert.Equal("dotnet", process.FileName); Assert.Equal("app.dll", process.Arguments[0]); Assert.Equal(Path.GetFullPath(Environment.CurrentDirectory), process.WorkingDirectory);
        Assert.Equal(TimeSpan.FromSeconds(native.GetProperty("timeout").GetDouble()), process.Timeout); Assert.Empty(trace);
    }
    [Fact]
    public void OptionalArgumentsPreserveEmptyConnectionAndEnvironmentAndUseArgumentList()
    {
        var listener = new QueueListener(Environment.CurrentDirectory, "dotnet", ["app path.dll"]);
        var options = new QueueListenerOptions { Name = "worker name", Environment = "", Force = true, Timeout = 0 };
        var process = listener.MakeProcess("", "queue with spaces;$(literal)", options);
        Assert.Equal(new[] { "app path.dll", "queue:work", "", "--once", "--name=worker name", "--queue=queue with spaces;$(literal)", "--backoff=0", "--memory=128", "--sleep=3", "--tries=1", "--force", "--env=" }, process.Arguments);
        Assert.Null(process.Timeout); options.Name = "changed"; Assert.Equal("--name=worker name", process.Arguments[4]);
    }
    [Theory]
    [InlineData(0, true)]
    [InlineData(-1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void MemoryThresholdIncludesZeroAndEquality(double limit, bool exceeded)
        => Assert.Equal(exceeded, new QueueListener(Environment.CurrentDirectory, "dotnet", memoryUsageMiB: () => 2).MemoryExceeded(limit));

    [Fact]
    public async Task ListenerRepeatsSameCommandDefinitionUntilStopped()
    {
        var listener = new LoopListener(); await listener.ListenAsync(null, "q", new() { Rest = 0 });
        Assert.Equal(2, listener.Runs); Assert.Same(listener.First, listener.Last); Assert.True(listener.IsStopped);
    }
    [Fact]
    public async Task OutputIsForwardedBeforeTheParentMemoryCheckAndNonzeroExitStillChecksMemory()
    {
        var trace = new List<string>(); var listener = new QueueListener(Environment.CurrentDirectory, "dotnet", memoryUsageMiB: () => { trace.Add("memory"); return 2; });
        listener.OutputHandler = value => trace.Add(value.Stream + ":" + value.Data);
        await listener.RunProcessAsync(new OutputProcess(), 1); Assert.Equal(new[] { "StandardOutput:out", "StandardError:err", "memory" }, trace); Assert.True(listener.IsStopped);
    }
    private static void Equal(JsonElement expected, object actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), expected.GetRawText() + "\n" + JsonSerializer.Serialize(actual));
    private sealed class ProbeListener(List<object> trace, bool exceeded) : QueueListener(Environment.CurrentDirectory, "dotnet", ["app.dll"])
    {
        public override bool MemoryExceeded(object? memoryLimit) { trace.Add(new { kind = "memoryExceeded", memory = memoryLimit, result = exceeded }); return exceeded; }
        public override void Stop() { trace.Add(new { kind = "stop" }); base.Stop(); }
    }
    private sealed class RecordingProcess(List<object> trace) : IQueueListenerProcess
    {
        public Task<int> RunAsync(Action<QueueListenerOutput>? output, CancellationToken cancellationToken)
        { Assert.NotNull(output); trace.Add(new { kind = "run", callback = true, environment = Array.Empty<object>(), result = 0 }); return Task.FromResult(0); }
    }
    private sealed class OutputProcess : IQueueListenerProcess
    {
        public Task<int> RunAsync(Action<QueueListenerOutput>? output, CancellationToken cancellationToken)
        { output!(new(QueueListenerOutputStream.StandardOutput, "out")); output(new(QueueListenerOutputStream.StandardError, "err")); return Task.FromResult(7); }
    }
    private sealed class LoopListener() : QueueListener(Environment.CurrentDirectory, "dotnet")
    {
        public int Runs; public IQueueListenerProcess? First, Last;
        public override Task RunProcessAsync(IQueueListenerProcess process, object? memoryLimit, CancellationToken cancellationToken)
        { First ??= process; Last = process; if (++Runs == 2) Stop(); return Task.CompletedTask; }
    }
}
