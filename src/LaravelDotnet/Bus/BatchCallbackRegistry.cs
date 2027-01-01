using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Bus;

public interface IBatchCallbackRegistry
{
    Delegate Resolve(string name, IServiceProvider services);
}

/// <summary>Application-owned handlers for stable callback keys stored with durable batches.</summary>
public sealed class BatchCallbackRegistry : IBatchCallbackRegistry
{
    private readonly ConcurrentDictionary<string, Func<IServiceProvider, Delegate>> handlers = new(StringComparer.Ordinal);
    public BatchCallbackRegistry Register(string name, Delegate handler)
    {
        ArgumentException.ThrowIfNullOrEmpty(name); ArgumentNullException.ThrowIfNull(handler);
        return Register(name, _ => handler);
    }
    public BatchCallbackRegistry Register(string name, Func<IServiceProvider, Delegate> factory)
    {
        ArgumentException.ThrowIfNullOrEmpty(name); ArgumentNullException.ThrowIfNull(factory);
        handlers[name] = factory; return this;
    }
    public Delegate Resolve(string name, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (!handlers.TryGetValue(name, out var factory)) throw new KeyNotFoundException($"Batch callback [{name}] has not been registered.");
        return factory(services) ?? throw new InvalidOperationException($"Batch callback [{name}] did not resolve a handler.");
    }
}

public static class BatchCallback
{
    public static Action<Batch, Exception?> Named(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name); return new NamedBatchCallback(name).Invoke;
    }
}

internal sealed class NamedBatchCallback(string name)
{
    internal string Name { get; } = name;
    internal void Invoke(Batch batch, Exception? error)
    {
        if (Name == DurableBatchContinuation.ResumeName) { DurableBatchContinuation.Resume(batch); return; }
        if (Name == DurableBatchContinuation.CatchName) { DurableBatchContinuation.Catch(batch, error); return; }
        var callback = batch.RuntimeServices.GetRequiredService<IBatchCallbackRegistry>().Resolve(Name, batch.RuntimeServices);
        BatchCallbacks.InvokeAndWait(callback, [batch, error]);
    }
}
