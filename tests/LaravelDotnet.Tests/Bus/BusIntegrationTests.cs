using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public sealed class BusIntegrationTests
{
    [Fact]
    public void MappedHandlersHonorScopedDependenciesAndPropagateTheirOwnExceptions()
    {
        using var services = new ServiceCollection().AddScoped<ScopedDependency>().AddScoped<ScopedHandler>()
            .AddLaravelBus(options => options.Map<Command, ScopedHandler>()).BuildServiceProvider(validateScopes: true);
        using var first = services.CreateScope(); using var second = services.CreateScope();
        var bus = first.ServiceProvider.GetRequiredService<BusDispatcher>();
        Assert.Same(bus, first.ServiceProvider.GetRequiredService<BusDispatcher>());
        var command = new Command();
        Assert.True(bus.HasCommandHandler(command)); Assert.IsType<ScopedHandler>(bus.GetCommandHandler(command));
        var dependency = Assert.IsType<ScopedDependency>(bus.Dispatch(command));
        Assert.Same(dependency, bus.DispatchNow(command));
        Assert.NotSame(dependency, second.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(command));
        Assert.False(bus.HasCommandHandler(new ThrowingCommand()));
        Assert.Throws<CommandFailure>(() => bus.DispatchNow(new ThrowingCommand()));
    }
    [Fact]
    public void QueueResolutionUsesTheCurrentScopeAndDirectDispatchSkipsIt()
    {
        using var services = new ServiceCollection().AddScoped<CountingQueue>()
            .AddLaravelBus(options => { options.QueueResolver = (provider, _) => provider.GetRequiredService<CountingQueue>(); options.Routes.Set<QueuedCommand>("mail", "database"); })
            .BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope(); var bus = scope.ServiceProvider.GetRequiredService<BusDispatcher>();
        var command = new QueuedCommand();
        Assert.Equal("handled", bus.DispatchNow(command));
        var queue = scope.ServiceProvider.GetRequiredService<CountingQueue>(); Assert.Equal(0, queue.Pushes);
        Assert.Equal("queued", bus.Dispatch(command)); Assert.Equal(1, queue.Pushes); Assert.Equal("mail", queue.LastQueue);
        Assert.Equal("queued", bus.DispatchSync(command)); Assert.Equal("sync", command.Connection);
    }
    [Fact]
    public void DelegateCommandsReceiveServicesAndReplacingMiddlewareKeepsReturnValues()
    {
        var dependency = new ScopedDependency(); using var services = new ServiceCollection().AddSingleton(dependency).BuildServiceProvider();
        var bus = new BusDispatcher(services);
        Assert.Same(dependency, bus.Dispatch((Func<ScopedDependency, object>)(value => value)));
        bus.PipeThrough((_, _) => "first"); Assert.Equal("first", bus.DispatchNow(new ThrowingCommand()));
        bus.PipeThrough((_, _) => "replacement"); Assert.Equal("replacement", bus.DispatchNow(new ThrowingCommand()));
        Assert.Throws<InvalidOperationException>(() => bus.DispatchToQueue(new QueuedCommand()));
    }
    [Fact]
    public void RouteSnapshotsKeepRegistrationOrderAndDoNotMutateTheRegistry()
    {
        var routes = new QueueRoutes().Set<Command>("first").Set<QueuedCommand>("second");
        var snapshot = routes.All(); Assert.Equal(new[] { typeof(Command), typeof(QueuedCommand) }, snapshot.Keys);
        snapshot.Clear(); Assert.Equal("first", routes.GetQueue(new Command()));
        routes.Forward("reports", "processing", "cloud");
        Assert.Equal("processing", routes.ForwardedQueue("reports", "cloud"));
        Assert.Equal("reports", routes.ForwardedQueue("reports", "other"));
    }
    private sealed class Command { }
    private sealed class ScopedDependency { public ScopedDependency() { } }
    private sealed class ScopedHandler(ScopedDependency dependency) { public object Handle(Command command) => dependency; }
    private sealed class CommandFailure : Exception { }
    private sealed class ThrowingCommand { public void Handle() => throw new CommandFailure(); }
    private sealed class QueuedCommand : Queueable, IShouldQueue { public string Handle() => "handled"; }
    private sealed class CountingQueue : IQueue
    {
        public CountingQueue() { }
        public int Pushes { get; private set; }
        public string? LastQueue { get; private set; }
        public object? Push(object command, string? queue = null) { Pushes++; LastQueue = queue; return "queued"; }
        public object? Later(object delay, object command, string? queue = null) => Push(command, queue);
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) { foreach (var command in commands) Push(command, queue); }
    }
}
