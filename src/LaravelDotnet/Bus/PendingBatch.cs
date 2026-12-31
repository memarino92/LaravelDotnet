using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Bus;

public interface IBatchTermination { void Register(Action callback); }
public sealed class BatchTermination : IBatchTermination
{
    private readonly List<Action> callbacks = [];
    public void Register(Action callback) { ArgumentNullException.ThrowIfNull(callback); callbacks.Add(callback); }
    public void Terminate() { while (callbacks.Count > 0) { var callback = callbacks[0]; callbacks.RemoveAt(0); callback(); } }
}

public sealed class PendingBatch
{
    [NonSerialized] private readonly IServiceProvider services;
    public PendingBatch(IServiceProvider services, IEnumerable<object?> jobs)
    {
        ArgumentNullException.ThrowIfNull(services); ArgumentNullException.ThrowIfNull(jobs); this.services = services;
        foreach (var job in jobs.Where(Arr.Truthy)) { EnsureBatchable(job); Jobs.Add(job!); }
    }
    public string Name { get; set; } = "";
    public List<object> Jobs { get; } = [];
    public Dictionary<string, object?> Options { get; set; } = new(StringComparer.Ordinal);
    public PendingBatch Add(object? jobs) { foreach (var job in Wrap(jobs)) { EnsureBatchable(job); Jobs.Add(job!); } return this; }
    internal static object?[] Wrap(object? value) => value switch
    {
        null => [], PhpValueArray array => array.Select(pair => pair.Value).ToArray(), Collection collection => collection.All().Values.ToArray(), IDictionary map => map.Values.Cast<object?>().ToArray(),
        IEnumerable values when value is not string => values.Cast<object?>().ToArray(), _ => [value],
    };
    private static void EnsureBatchable(object? job)
    {
        foreach (var item in job is Array array ? array.Cast<object?>() : new[] { job })
        {
            if (item is PendingBatch or Delegate) return;
            if (item is not IBatchable) throw new InvalidOperationException($"Attempted to batch job [{item?.GetType().FullName ?? "null"}], but it does not implement IBatchable.");
        }
    }
    public PendingBatch WithName(string name) { ArgumentNullException.ThrowIfNull(name); Name = name; return this; }
    public PendingBatch OnConnection(object connection) { Options["connection"] = QueueOption.Required(connection); return this; }
    public PendingBatch OnQueue(object? queue) { Options["queue"] = QueueOption.Optional(queue); return this; }
    public string? Connection() => (string?)Options.GetValueOrDefault("connection");
    public string? Queue() => (string?)Options.GetValueOrDefault("queue");
    public PendingBatch WithOption(string key, object? value) { Options[key] = value; return this; }
    private PendingBatch Register(string key, Delegate callback)
    { ArgumentNullException.ThrowIfNull(callback); Options[key] = Callbacks(key).Append(callback).ToArray(); return this; }
    private Delegate[] Callbacks(string key) => Options.TryGetValue(key, out var value) ? Wrap(value).Cast<Delegate>().ToArray() : [];
    public PendingBatch Before(Delegate callback) => Register("before", callback);
    public PendingBatch Progress(Delegate callback) => Register("progress", callback);
    public PendingBatch Then(Delegate callback) => Register("then", callback);
    public PendingBatch Catch(Delegate callback) => Register("catch", callback);
    public PendingBatch Finally(Delegate callback) => Register("finally", callback);
    public Delegate[] BeforeCallbacks() => Callbacks("before");
    public Delegate[] ProgressCallbacks() => Callbacks("progress");
    public Delegate[] ThenCallbacks() => Callbacks("then");
    public Delegate[] CatchCallbacks() => Callbacks("catch");
    public Delegate[] FinallyCallbacks() => Callbacks("finally");
    public Delegate[] FailureCallbacks() => Callbacks("failure");
    public PendingBatch AllowFailures(object? value = null)
    {
        if (value is not bool) foreach (var callback in Wrap(value).OfType<Delegate>()) Register("failure", callback);
        Options["allowFailures"] = value is not false; return this;
    }
    public bool AllowsFailures() => Options.GetValueOrDefault("allowFailures") is true;
    private Batch Store(IBatchRepository repository)
    {
        var batch = repository.Store(Name, Options);
        foreach (var callback in BeforeCallbacks()) BatchCallbacks.InvokeSafely(callback, batch, null, services);
        return batch;
    }
    public Batch Dispatch()
    {
        var repository = services.GetRequiredService<IBatchRepository>(); Batch? batch = null;
        try { batch = Store(repository); batch = batch.Add(Jobs); }
        catch { if (batch is not null) repository.Delete(batch.Id); throw; }
        services.GetRequiredService<EventDispatcher>().DispatchEvent(new Events.BatchDispatched(batch)); return batch;
    }
    public Batch DispatchAfterResponse()
    {
        var batch = Store(services.GetRequiredService<IBatchRepository>());
        services.GetRequiredService<IBatchTermination>().Register(() =>
        {
            Batch current;
            try { current = batch.Add(Jobs); } catch { batch.Delete(); throw; }
            services.GetRequiredService<EventDispatcher>().DispatchEvent(new Events.BatchDispatched(current));
        });
        return batch;
    }
    public Batch? DispatchIf(object? condition) => Arr.Truthy(Resolve(condition)) ? Dispatch() : null;
    public Batch? DispatchUnless(object? condition) => Arr.Truthy(Resolve(condition)) ? null : Dispatch();
    private static object? Resolve(object? condition) => condition is Delegate callback ? BatchCallbacks.Invoke(callback, []) : condition;
}

internal static class BatchCallbacks
{
    internal static object? Invoke(Delegate callback, object?[] arguments)
    {
        try { return callback.DynamicInvoke(arguments.Take(callback.GetType().GetMethod("Invoke")!.GetParameters().Length).ToArray()); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
    internal static object? InvokeAndWait(Delegate callback, object?[] arguments)
    {
        var context = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            return CallQueuedHandler.AwaitResult(Invoke(callback, arguments)).AsTask().GetAwaiter().GetResult();
        }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
    }
    internal static void InvokeSafely(Delegate callback, Batch batch, Exception? error, IServiceProvider? services)
    {
        try { InvokeAndWait(callback, [batch, error]); }
        catch (Exception failure) { services?.GetService<IQueueExceptionReporter>()?.Report(failure); }
    }
}
