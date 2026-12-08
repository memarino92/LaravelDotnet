using LaravelDotnet.Events;
using Xunit;

namespace LaravelDotnet.Tests.Events;

// Laravel tests/Events/EventsDispatcherTest.php.
public class EventDispatcherTests
{
    [Fact]
    public void DispatchesExactThenWildcardListenersAndPreservesDuplicateRegistrations()
    {
        var events = new EventDispatcher();
        events.Listen("user.*", message => $"{message.Name}:{message.Payload[0]}");
        events.Listen("*", _ => "any");
        Func<EventContext, object?> listener = _ => 0;
        events.Listen("user.created", listener);
        events.Listen("user.created", listener);
        Assert.True(events.HasListeners("user.created"));
        Assert.Equal(new object?[] { 0, 0, "user.created:taylor", "any" }, events.Dispatch("user.created", "taylor"));
        events.Forget("user.created");
        events.Forget("*");
        Assert.True(events.HasListeners("user.created"));
        events.Forget("user.*");
        Assert.False(events.HasListeners("user.created"));
        Assert.Empty(events.Dispatch("user.created"));
    }

    [Fact]
    public void FalseStopsDispatchButOtherFalseyValuesContinue()
    {
        var events = new EventDispatcher();
        events.Listen("foo", _ => (object?)null);
        events.Listen("foo", _ => "");
        events.Listen("foo", _ => 0);
        events.Listen("foo", _ => false);
        events.Listen("foo", _ => { Assert.Fail("Propagation should have stopped."); });
        Assert.Equal(new object?[] { null, "", 0 }, events.Dispatch("foo"));
        Assert.Equal("", events.Until("foo"));
        Assert.Null(events.Until("unregistered"));
        events.Listen("other", _ => false);
        Assert.Equal(false, events.Until("other"));
    }

    [Fact]
    public void NestedDispatchTakesAFreshListenerSnapshot()
    {
        var events = new EventDispatcher();
        var seen = new List<string>();
        events.Listen("outer", _ =>
        {
            events.Forget("outer");
            events.Listen("inner", _ => { seen.Add("inner"); });
            events.Dispatch("inner");
        });
        events.Listen("outer", _ => { seen.Add("outer"); });
        events.Dispatch("outer");
        Assert.Equal(["inner", "outer"], seen);
        Assert.Empty(events.Dispatch("outer"));
    }

    [Fact]
    public void PushedEventsUseTheListenersPresentAtFlushAndCanBeForgotten()
    {
        var events = new EventDispatcher();
        var seen = new List<object?>();
        object?[] payload = ["taylor"];
        events.Push("update", payload);
        payload[0] = "changed";
        events.Push("update", "otwell");
        events.Listen("update", message => { seen.Add(message.Payload.Single()); });
        Assert.Empty(seen);
        events.Flush("update");
        Assert.Equal(["taylor", "otwell"], seen);
        events.ForgetPushed();
        events.Flush("update");
        Assert.Equal(2, seen.Count);
        Assert.True(events.HasListeners("update"));
    }
}
