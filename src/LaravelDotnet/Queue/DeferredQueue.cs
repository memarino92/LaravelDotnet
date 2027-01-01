using LaravelDotnet.Events;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

/// <summary>Defers synchronous queue execution to the owning scope's completion boundary.</summary>
public sealed class DeferredQueue : SyncQueue
{
    private readonly DeferredCallbackCollection callbacks;
    public DeferredQueue(IServiceProvider services, DeferredCallbackCollection callbacks, bool dispatchAfterCommit = false,
        EventDispatcher? events = null, IQueueTransactions? transactions = null, IQueueCommandSerializer? serializer = null, TimeProvider? clock = null)
        : base(services, dispatchAfterCommit, events, transactions, serializer, clock)
    {
        ArgumentNullException.ThrowIfNull(callbacks);
        this.callbacks = callbacks;
    }

    public override DeferredCallback Push(object command, string? queue = null) => callbacks.Defer(() => base.Push(command, queue));
}
