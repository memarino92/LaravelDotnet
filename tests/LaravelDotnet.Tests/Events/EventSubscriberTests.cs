using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Events;

public class EventSubscriberTests
{
    // EventsSubscriberTest::testEventSubscribeCanAcceptObject and testEventSubscribeCanReturnMappings.
    [Fact]
    public void SubscriberObjectsCanRegisterMultipleHandlersInOrder()
    {
        var log = new List<string>();
        var events = new EventDispatcher();
        events.Subscribe(new Subscriber(log));
        events.Dispatch("myEvent1");
        events.Dispatch("myEvent2");
        Assert.Equal(["L1", "L2", "L3"], log);
    }

    // EventsDispatcherTest::testListenersObjectsCreationOrder and test_Listener_object_creation_is_lazy.
    [Fact]
    public void LazyListenersHonorServiceLifetimesAndAreSkippedAfterAHalt()
    {
        var log = new List<string>();
        var services = new ServiceCollection().AddSingleton(log).AddScoped<Subscriber>().AddTransient<Listener>()
            .AddLaravelEvents(events =>
            {
                events.Subscribe<Subscriber>();
                events.Listen<Listener>("foo");
                events.Listen("foo", _ => false);
                events.Listen<Listener>("foo");
                events.Listen<Order, Listener>();
            });
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using (var scope = provider.CreateScope())
        {
            var events = scope.ServiceProvider.GetRequiredService<EventDispatcher>();
            Assert.Empty(log);
            Assert.Same(events, scope.ServiceProvider.GetRequiredService<EventDispatcher>());
            Assert.Equal(new object?[] { "foo" }, events.Dispatch("foo"));
            Assert.Equal(new object?[] { 42 }, events.DispatchEvent(new Order(42)));
            Assert.Equal(["create", "foo", "create", "order"], log);
        }
        Assert.Equal(["create", "foo", "create", "order", "dispose", "dispose"], log);
        using var second = provider.CreateScope();
        var another = second.ServiceProvider.GetRequiredService<EventDispatcher>();
        another.Dispatch("myEvent2");
        Assert.Equal("L3", log[^1]);
    }

    private sealed record Order(int Number);

    [Fact]
    public void ExplicitListenerMethodsAreResolvedLazilyForEachRegistration()
    {
        var log = new List<string>();
        using var provider = new ServiceCollection()
            .AddTransient(_ => { log.Add("create"); return new CustomListener(); }).BuildServiceProvider();
        var events = new EventDispatcher(provider);
        events.Listen<CustomListener>("event", (listener, context) => listener.Receive(context.Payload[0]));
        events.Listen<CustomListener>("event", (listener, context) => listener.Receive(context.Payload[0]));
        events.Listen<Order, CustomListener>((listener, order) => listener.Receive(order.Number));
        Assert.Empty(log);
        Assert.Equal(new object?[] { "foo", "foo" }, events.Dispatch("event", "foo"));
        Assert.Equal(27, events.UntilEvent(new Order(27)));
        Assert.Equal(new[] { "create", "create", "create" }, log);
    }

    private sealed class CustomListener
    {
        public object? Receive(object? value) => value;
    }

    private sealed class Subscriber(List<string> log) : IEventSubscriber
    {
        public void Subscribe(EventDispatcher events) =>
            events.Subscribe(new Dictionary<string, IReadOnlyList<Func<EventContext, object?>>>
            {
                ["myEvent1"] = [_ => Record("L1"), _ => Record("L2")],
                ["myEvent2"] = [_ => Record("L3")]
            });

        private object? Record(string name) { log.Add(name); return null; }
    }

    private sealed class Listener : IEventListener<EventContext>, IEventListener<Order>, IDisposable
    {
        private readonly List<string> log;
        public Listener(List<string> log) { this.log = log; log.Add("create"); }
        public object? Handle(EventContext message) { log.Add(message.Name); return message.Name; }
        public object? Handle(Order message) { log.Add("order"); return message.Number; }
        public void Dispose() => log.Add("dispose");
    }
}
