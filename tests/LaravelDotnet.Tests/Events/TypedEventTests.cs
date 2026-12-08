using LaravelDotnet.Events;
using Xunit;

namespace LaravelDotnet.Tests.Events;

// EventsDispatcherTest::testClassesWork, testEventClassesArePayload, testInterfacesWork, testBothClassesAndInterfacesWork.
public class TypedEventTests
{
    private interface IOrderEvent;
    private abstract record OrderEvent;
    private sealed record OrderPlaced(int Id) : OrderEvent, IOrderEvent;

    [Fact]
    public void DispatchUsesTheRuntimeClassAndPreservesPayloadIdentityForEveryListener()
    {
        var events = new EventDispatcher();
        IOrderEvent message = new OrderPlaced(42);
        var seen = new List<object>();
        events.Listen<IOrderEvent>(e => { seen.Add(e); return "interface"; });
        events.Listen("*OrderPlaced", context =>
        {
            Assert.Equal(typeof(OrderPlaced).FullName, context.Name);
            seen.Add(context.Payload.Single()!);
            return "wildcard";
        });
        events.Listen<OrderEvent>(_ => { Assert.Fail("A base class is not an interface listener."); });
        events.Listen<OrderPlaced>(e => { seen.Add(e); return "concrete"; });
        Assert.Equal(new object?[] { "concrete", "wildcard", "interface" }, events.DispatchEvent(message));
        Assert.Equal(3, seen.Count);
        Assert.All(seen, item => Assert.Same(message, item));
    }

    [Fact]
    public void HaltingAndForgettingUseTheRegisteredType()
    {
        var events = new EventDispatcher();
        events.Listen<IOrderEvent>(_ => "interface");
        events.Listen<OrderPlaced>(_ => false);
        Assert.Empty(events.DispatchEvent(new OrderPlaced(1)));
        Assert.Equal(false, events.UntilEvent(new OrderPlaced(1)));
        events.Forget<OrderPlaced>();
        Assert.Equal("interface", events.UntilEvent(new OrderPlaced(1)));
        events.Forget<IOrderEvent>();
        Assert.Null(events.UntilEvent(new OrderPlaced(1)));
    }
}
