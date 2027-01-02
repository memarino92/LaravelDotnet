using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleConfirmationTests
{
    public static IEnumerable<object[]> Cases() => Rows("cases");
    public static IEnumerable<object[]> Sequences() => Rows("sequences");
    private static IEnumerable<object[]> Rows(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-confirmation.json")));
        foreach (var row in fixture.RootElement.GetProperty(name).EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task ConfirmationNormalizationDefaultsAndReaderStateMatchLaravel(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var reader = new ConfirmationReader(row.GetProperty("feed").GetString()!); using var output = new StringWriter();
        var command = new Command(); command.SetInput(new CommandInput { IsInteractive = row.GetProperty("interactive").GetBoolean() }); command.SetReader(reader); command.SetOutput(output);
        Assert.Equal(row.GetProperty("result").GetBoolean(), await command.ConfirmAsync("Confirm", row.GetProperty("fallback").GetBoolean()));
        Assert.Equal(row.GetProperty("remaining").GetString(), reader.ReadToEnd());
        Assert.Equal(row.GetProperty("finalInteractive").GetBoolean(), command.Input().IsInteractive);
        Assert.Equal(row.GetProperty("outputEmpty").GetBoolean(), output.ToString().Length == 0);
    }
    [Theory, MemberData(nameof(Sequences))]
    public async Task RepeatedConfirmationsKeepTheNativeInputState(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var reader = new ConfirmationReader(row.GetProperty("feed").GetString()!); using var output = new StringWriter();
        var command = new Command(); command.SetReader(reader); command.SetOutput(output);
        var answers = new[] { await command.ConfirmAsync("Confirm"), await command.ConfirmAsync("Confirm", true) };
        Assert.Equal(row.GetProperty("results").EnumerateArray().Select(value => value.GetBoolean()), answers);
        Assert.Equal(row.GetProperty("remaining").GetString(), reader.ReadToEnd());
        Assert.Equal(row.GetProperty("finalInteractive").GetBoolean(), command.Input().IsInteractive);
        output.Write("still open"); Assert.EndsWith("still open", output.ToString());
    }
    [Fact]
    public async Task ConfirmationInheritsInvocationCancellationAndReleasesTheApplicationForReuse()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); await using var app = new ConsoleApplication(services) { ShellVerbosity = 0 };
        var command = new ConfirmCommand(); app.Add(command); using var reader = new WaitingReader();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var running = app.CallAsync("confirm", input: reader, cancellationToken: cancellation.Token).AsTask();
        try
        {
            await reader.Started.Task.WaitAsync(cancellation.Token); cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        }
        finally { cancellation.Cancel(); try { await running; } catch (OperationCanceledException) { } }
        Assert.Null(command.Answer); Assert.Null(app.CommandChain); Assert.False(reader.Disposed);
        using var secondReader = new StringReader("yes\n"); Assert.Equal(0, await app.CallAsync("confirm", input: secondReader)); Assert.True(command.Answer); Assert.Null(app.CommandChain);
    }
    private sealed class ConfirmCommand : Command
    {
        public bool? Answer;
        protected override string Signature => "confirm";
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken) { Answer = await ConfirmAsync("Confirm"); return 0; }
    }
    private sealed class ConfirmationReader(string value) : StringReader(value)
    {
        private bool ended;
        public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested(); if (ended) throw new InvalidOperationException("Confirmation retried an exhausted reader.");
            var answer = base.ReadLine(); ended = answer is null; return ValueTask.FromResult(answer);
        }
    }
    private sealed class WaitingReader : TextReader
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Disposed;
        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken) { Started.TrySetResult(); await Task.Delay(Timeout.Infinite, cancellationToken); return null; }
        protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); }
    }
}
