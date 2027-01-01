using System.Collections.Concurrent;

namespace LaravelDotnet.Bus;

public interface IChainCatchCallbackRegistry
{
    Delegate Resolve(string name, IServiceProvider services);
}

/// <summary>Stable names for chain failure handlers resolved in the consuming job's scope.</summary>
public sealed class ChainCatchCallbackRegistry : IChainCatchCallbackRegistry
{
    private readonly ConcurrentDictionary<string, Func<IServiceProvider, Delegate>> handlers = new(StringComparer.Ordinal);
    public ChainCatchCallbackRegistry Register(string name, Delegate handler)
    {
        ArgumentNullException.ThrowIfNull(handler); return Register(name, _ => handler);
    }
    public ChainCatchCallbackRegistry Register(string name, Func<IServiceProvider, Delegate> factory)
    {
        ArgumentException.ThrowIfNullOrEmpty(name); ArgumentNullException.ThrowIfNull(factory); handlers[name] = factory; return this;
    }
    public Delegate Resolve(string name, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (!handlers.TryGetValue(name, out var factory)) throw new KeyNotFoundException($"Chain catch callback [{name}] has not been registered.");
        return factory(services) ?? throw new InvalidOperationException($"Chain catch callback [{name}] did not resolve a handler.");
    }
}

public static class ChainCatchCallback
{
    public static Action<Exception?> Named(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name); return new NamedChainCatchCallback(name).Invoke;
    }
}

internal sealed class NamedChainCatchCallback(string name)
{
    internal string Name { get; } = name;
    public void Invoke(Exception? error) => throw new InvalidOperationException("A named chain catch callback requires the consuming service provider.");
}
