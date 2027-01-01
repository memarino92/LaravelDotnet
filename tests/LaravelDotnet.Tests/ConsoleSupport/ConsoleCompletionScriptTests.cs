using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleCompletionScriptTests
{
    public static IEnumerable<object[]> ScriptCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        foreach (var row in fixture.RootElement.GetProperty("completionScripts").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(ScriptCases))]
    public async Task CompletionScriptAndUnsupportedShellMatchNative(string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider();
        await using var application = new ConsoleApplication(services, version: "testing") { Invocation = "php artisan", Shell = "" };
        var values = new Dictionary<string, object?>();
        if (row.GetProperty("shell").ValueKind == JsonValueKind.String) values["shell"] = row.GetProperty("shell").GetString();
        Assert.Equal(row.GetProperty("status").GetInt32(), await application.CallValuesAsync("completion", values));
        Assert.Equal(row.GetProperty("output").GetString(), application.Output());
    }

    [Fact]
    public async Task ShellDetectionUsesTheConfiguredShellBasenameAndExecutableName()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        await using var application = new ConsoleApplication(services) { Invocation = "my-app", Shell = "/bin/bash" };
        Assert.Equal(0, await application.CallValuesAsync("completion", new Dictionary<string, object?>()));
        var output = application.Output();
        Assert.Contains("_sf_my-app()", output); Assert.DoesNotContain("{{ COMMAND_NAME }}", output); Assert.DoesNotContain("{{ VERSION }}", output);
    }

    [Fact]
    public async Task DebugLogReadsTheLastTenLinesFollowsAppendsAndReleasesTheFileOnCancellation()
    {
        var executable = "laravel-test-" + Guid.NewGuid().ToString("N");
        var path = Path.Combine(Path.GetTempPath(), "sf_" + executable + ".log");
        using var services = new ServiceCollection().BuildServiceProvider();
        await using var application = new ConsoleApplication(services) { Invocation = executable };
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var writer = new ObservingWriter();
        try
        {
            await File.WriteAllTextAsync(path, string.Concat(Enumerable.Range(1, 12).Select(index => "line" + index + "\n")), cancellation.Token);
            var call = application.CallValuesAsync("completion", new Dictionary<string, object?> { ["--debug"] = true }, writer, cancellationToken: cancellation.Token).AsTask();
            try
            {
                await writer.Initial.Task.WaitAsync(cancellation.Token);
                await File.AppendAllTextAsync(path, "appended\n", cancellation.Token);
                await writer.Appended.Task.WaitAsync(cancellation.Token);
            }
            finally { cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call); }
            Assert.Equal(string.Concat(Enumerable.Range(3, 10).Select(index => "line" + index + "\n")) + "appended\n", writer.ToString());
            Assert.Equal(0, await application.CallValuesAsync("completion", new Dictionary<string, object?> { ["shell"] = "bash" }));
            Assert.Contains("_sf_" + executable + "()", application.Output());
            using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally { File.Delete(path); }
    }

    private sealed class ObservingWriter : StringWriter
    {
        public TaskCompletionSource Initial { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Appended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
        {
            Write(buffer.Span);
            if (ToString().Contains("line12\n", StringComparison.Ordinal)) Initial.TrySetResult();
            if (ToString().Contains("appended\n", StringComparison.Ordinal)) Appended.TrySetResult();
            return Task.CompletedTask;
        }
    }
}
