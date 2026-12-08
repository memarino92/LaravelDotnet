using LaravelDotnet.Events;
using Xunit;

namespace LaravelDotnet.Tests.Events;

// EventsDispatcherTest::testDeferEventExecution, testDeferSpecificNestedEvents and testDeferSpecificObjectEvents.
public class DeferredEventTests
{
    private sealed record Order(int Id);

    [Fact]
    public void NestedSelectiveScopesFlushInOrderAndReturnTheCallbackResult()
    {
        var events = new EventDispatcher();
        var seen = new List<object?>();
        events.Listen("*", e => { seen.Add(e.Payload.Single()); });
        var result = events.Defer(() =>
        {
            events.Dispatch("foo", "outer-first");
            events.Dispatch("bar", "immediate");
            events.Defer(() =>
            {
                events.Dispatch("foo", "inner");
                Assert.Equal(["immediate"], seen);
            });
            Assert.Equal(["immediate", "inner"], seen);
            events.Dispatch("foo", "outer-last");
            return 17;
        }, ["foo"]);
        Assert.Equal(17, result);
        Assert.Equal(["immediate", "inner", "outer-first", "outer-last"], seen);
    }

    [Fact]
    public void ReplayPreservesObjectIdentityAndHaltingBehavior()
    {
        var events = new EventDispatcher();
        var order = new Order(3);
        var calls = 0;
        events.Listen<Order>(e => { Assert.Same(order, e); calls++; return false; });
        events.Listen<Order>(_ => { Assert.Fail("Halting listener must stop propagation."); });
        events.Defer(() =>
        {
            Assert.Null(events.UntilEvent(order));
            Assert.Equal(0, calls);
        }, [typeof(Order).FullName!]);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task AsyncScopeIsIsolatedAndFailureDiscardsPendingEvents()
    {
        var events = new EventDispatcher();
        var seen = new List<object?>();
        events.Listen("foo", e => { seen.Add(e.Payload.Single()); });
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = events.DeferAsync(async () =>
        {
            events.Dispatch("foo", "discarded");
            await release.Task;
            throw new InvalidOperationException("aborted");
        });
        events.Dispatch("foo", "outside");
        Assert.Equal(["outside"], seen);
        release.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => pending);
        await events.DeferAsync(async () =>
        {
            await Task.Yield();
            events.Dispatch("foo", "success");
            Assert.Equal(["outside"], seen);
        });
        Assert.Equal(["outside", "success"], seen);
    }
}
