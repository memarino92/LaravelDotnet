using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleApplicationLifetimeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisposalContinuesAfterFailuresAndDoesNotRepeatOwnedCleanup(bool asynchronous)
    {
        var trace = new Trace(); using var services = new ServiceCollection().AddSingleton(trace).BuildServiceProvider();
        var application = new ConsoleApplication(services); application.Resolve<Safe>(); application.Resolve<FailSync>(); application.Resolve<FailAsync>();
        var failure = asynchronous ? await Assert.ThrowsAsync<AggregateException>(() => application.DisposeAsync().AsTask()) : Assert.Throws<AggregateException>(application.Dispose);
        Assert.Equal(new[] { "async", "sync", "safe" }, trace.Disposed);
        Assert.Equal(new[] { "async failure", "sync failure" }, failure.InnerExceptions.Select(error => error.Message));
        application.Dispose(); await application.DisposeAsync(); Assert.Equal(3, trace.Disposed.Count);
        Assert.Throws<ObjectDisposedException>(() => application.All()); Assert.Throws<ObjectDisposedException>(() => application.Has("safe"));
        Assert.Throws<ObjectDisposedException>(() => application.Output()); Assert.Throws<ObjectDisposedException>(() => application.Discover(Array.Empty<Type>()));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => application.CallValuesAsync("safe", new Dictionary<string, object?>()).AsTask());
    }

    [Fact]
    public void SuppliedAndRegisteredCommandsKeepTheirExternalOwners()
    {
        var trace = new Trace(); using var services = new ServiceCollection().AddSingleton(trace).AddScoped<Registered>().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var supplied = new Supplied(trace);
        using (var scope = services.CreateScope())
        {
            using var application = new ConsoleApplication(scope.ServiceProvider);
            application.Add(supplied); application.Resolve<Registered>(); application.Resolve<Safe>(); application.Dispose();
            Assert.Equal(new[] { "safe" }, trace.Disposed);
        }
        Assert.Equal(new[] { "safe", "registered" }, trace.Disposed);
    }

    [Fact]
    public void FailedStartupCleansResolvedCommandsAndPreservesBothFailures()
    {
        var trace = new Trace(); using var services = new ServiceCollection().AddSingleton(trace).BuildServiceProvider();
        var events = new EventDispatcher(); var original = new InvalidOperationException("startup");
        events.Listen<ConsoleApplicationStarting>((Action<ConsoleApplicationStarting>)(value => { value.Application.Resolve<Safe>(); throw original; }));
        Assert.Same(original, Assert.Throws<InvalidOperationException>(() => new ConsoleApplication(services, events)));
        Assert.Equal(new[] { "safe" }, trace.Disposed);
        var failingEvents = new EventDispatcher();
        failingEvents.Listen<ConsoleApplicationStarting>((Action<ConsoleApplicationStarting>)(value => { value.Application.Resolve<FailSync>(); throw original; }));
        var failure = Assert.Throws<AggregateException>(() => new ConsoleApplication(services, failingEvents));
        Assert.Same(original, failure.InnerExceptions[0]); Assert.Equal("sync failure", failure.InnerExceptions[1].Message);
        Assert.Equal(new[] { "safe", "sync" }, trace.Disposed);
    }

    [Fact]
    public async Task OwnedBuffersReleaseCapacityOnFetchReplacementAndDisposalWithoutClosingHostWriters()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); using var application = new ConsoleApplication(services);
        var command = new BufferCommand(); application.Add(command);
        Assert.Equal(0, await application.CallAsync("buffer")); var first = Assert.IsType<StringWriter>(Assert.IsType<OutputStyle>(command.LastOutput).GetOutput());
        Assert.Equal(new string('x', 100_000), application.Output()); Assert.Equal(0, first.GetStringBuilder().Capacity);
        Assert.Equal(0, await application.CallAsync("buffer")); Assert.Throws<ObjectDisposedException>(() => first.Write("closed"));
        var second = Assert.IsType<StringWriter>(Assert.IsType<OutputStyle>(command.LastOutput).GetOutput()); Assert.Equal(0, await application.CallAsync("buffer"));
        Assert.Equal(0, second.GetStringBuilder().Capacity); Assert.Throws<ObjectDisposedException>(() => second.Write("closed"));
        var third = Assert.IsType<StringWriter>(Assert.IsType<OutputStyle>(command.LastOutput).GetOutput()); using var external = new StringWriter();
        Assert.Equal(0, await application.CallAsync("buffer", output: external)); Assert.Equal(0, third.GetStringBuilder().Capacity);
        application.Dispose(); external.Write("still open"); Assert.EndsWith("still open", external.ToString());
    }

    [Fact]
    public async Task ActiveInvocationsRejectDisposalAndReleaseTheirGuardAfterCancellation()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); await using var application = new ConsoleApplication(services);
        var command = new WaitingCommand(); application.Add(command); using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var running = application.CallAsync("wait", cancellationToken: cancellation.Token).AsTask();
        try
        {
            await command.Started.Task.WaitAsync(cancellation.Token);
            Assert.Throws<InvalidOperationException>(application.Dispose);
            await Assert.ThrowsAsync<InvalidOperationException>(() => application.DisposeAsync().AsTask());
            await Assert.ThrowsAsync<InvalidOperationException>(() => application.CallAsync("wait").AsTask());
        }
        finally { cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(5))); }
        Assert.Equal(7, await application.CallAsync("wait"));
    }

    public sealed class Trace { public List<string> Disposed { get; } = []; }
    public sealed class Safe(Trace trace) : Command, IDisposable { protected override string CommandName => "safe"; public void Dispose() => trace.Disposed.Add("safe"); }
    public sealed class Registered(Trace trace) : Command, IDisposable { protected override string CommandName => "registered"; public void Dispose() => trace.Disposed.Add("registered"); }
    public sealed class Supplied(Trace trace) : Command, IDisposable { protected override string CommandName => "supplied"; public void Dispose() => trace.Disposed.Add("supplied"); }
    public sealed class FailSync(Trace trace) : Command, IDisposable
    { protected override string CommandName => "fail-sync"; public void Dispose() { trace.Disposed.Add("sync"); throw new InvalidOperationException("sync failure"); } }
    public sealed class FailAsync(Trace trace) : Command, IAsyncDisposable
    { protected override string CommandName => "fail-async"; public async ValueTask DisposeAsync() { await Task.Yield(); trace.Disposed.Add("async"); throw new InvalidOperationException("async failure"); } }
    private sealed class BufferCommand : Command
    {
        protected override string CommandName => "buffer";
        public TextWriter? LastOutput { get; private set; }
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) { LastOutput = Output; Output.Write(new string('x', 100_000)); return ValueTask.FromResult(0); }
    }
    private sealed class WaitingCommand : Command
    {
        private bool waited;
        protected override string CommandName => "wait";
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        { if (!waited) { waited = true; Started.TrySetResult(); await Task.Delay(Timeout.Infinite, cancellationToken); } return 7; }
    }
}
