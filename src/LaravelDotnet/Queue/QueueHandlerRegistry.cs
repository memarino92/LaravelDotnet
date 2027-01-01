using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

/// <summary>Application-owned aliases for named queue handlers.</summary>
public sealed class QueueHandlerRegistry
{
    private readonly ConcurrentDictionary<string, Type> handlers = new(StringComparer.Ordinal);
    public QueueHandlerRegistry Register<T>(string alias) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        if (alias.Contains('@')) throw new ArgumentException("Handler aliases cannot contain @.", nameof(alias));
        if (alias is "LaravelDotnet.Queue.Command" or "LaravelDotnet.Queue.CallQueuedHandler") throw new ArgumentException("This handler alias is reserved for encoded commands.", nameof(alias));
        handlers[alias] = typeof(T); return this;
    }
    internal async ValueTask FireAsync(QueueJob job, IServiceProvider services)
    {
        var (alias, method) = Parse(job); var type = handlers.GetValueOrDefault(alias) ?? throw new InvalidOperationException("No named queue handler is registered for " + alias + ".");
        var target = ActivatorUtilities.GetServiceOrCreateInstance(services, type); job.ResolvedJob = target;
        await CallQueuedHandler.AwaitResult(Invoke(target, method, [job, job.Payload.GetValueOrDefault("data")])).ConfigureAwait(false);
    }
    internal async ValueTask FailedAsync(QueueJob job, Exception? error, IServiceProvider services)
    {
        var (alias, _) = Parse(job); if (!handlers.TryGetValue(alias, out var type) || type.GetMethod("Failed", BindingFlags.Public | BindingFlags.Instance) is null) return;
        var target = ActivatorUtilities.GetServiceOrCreateInstance(services, type); job.ResolvedJob = target;
        await CallQueuedHandler.AwaitResult(Invoke(target, "Failed", [job.Payload.GetValueOrDefault("data"), error, job.Uuid, job])).ConfigureAwait(false);
    }
    private static (string Alias, string Method) Parse(QueueJob job)
    {
        var name = job.Payload.GetValueOrDefault("job") as string ?? throw new InvalidOperationException("A named queue job requires a string handler."); var separator = name.IndexOf('@');
        return separator < 0 ? (name, "Fire") : (name[..separator], name[(separator + 1)..]);
    }
    private static object? Invoke(object target, string name, object?[] arguments)
    {
        var method = target.GetType().GetMethod(name, BindingFlags.Public | BindingFlags.Instance) ?? throw new InvalidOperationException("No public named queue handler method: " + name);
        try { return method.Invoke(target, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
}
