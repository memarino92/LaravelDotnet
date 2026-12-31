using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Bus;

/// <summary>Configures a first command and the captured jobs that follow it.</summary>
public sealed class PendingChain
{
    private readonly IServiceProvider services;
    private readonly BusDispatcher? dispatcher;
    public PendingChain(IServiceProvider services, object? job, IEnumerable<object?> chain, BusDispatcher? dispatcher = null)
    { ArgumentNullException.ThrowIfNull(services); ArgumentNullException.ThrowIfNull(chain); this.services = services; this.dispatcher = dispatcher; Job = job; Chain = chain.ToList(); }
    public object? Job { get; set; }
    public List<object?> Chain { get; set; }
    public string? Connection { get; set; }
    public string? Queue { get; set; }
    public object? Delay { get; set; }
    public List<Delegate> FailureCallbacks { get; set; } = [];
    public PendingChain OnConnection(object? connection) { Connection = QueueOption.Optional(connection); return this; }
    public PendingChain OnQueue(object? queue) { Queue = QueueOption.Optional(queue); return this; }
    public PendingChain WithDelay(object? delay) { Delay = delay; return this; }
    public PendingChain Catch(Delegate callback) { ArgumentNullException.ThrowIfNull(callback); FailureCallbacks.Add(callback); return this; }
    public Delegate[] CatchCallbacks() => FailureCallbacks.ToArray();
    public PendingChain Append(object? jobs)
    {
        var values = Queueable.Prepare(PendingBatch.Wrap(jobs)).ToList();
        if (!Arr.Truthy(Job)) { Job = values.FirstOrDefault(); if (values.Count > 0) values.RemoveAt(0); }
        Chain.AddRange(values); return this;
    }
    public PendingChain Prepend(object? jobs)
    {
        var values = Queueable.Prepare(PendingBatch.Wrap(jobs)).ToList();
        if (Arr.Truthy(Job)) Chain.Insert(0, Job);
        Job = values.FirstOrDefault(); if (values.Count > 0) values.RemoveAt(0);
        Chain.InsertRange(0, values); return this;
    }
    public object? Dispatch(params object?[] constructorArguments)
    {
        var command = Job;
        if (command is Type type)
        {
            try { command = Activator.CreateInstance(type, BindingFlags.Public | BindingFlags.Instance | BindingFlags.CreateInstance | BindingFlags.OptionalParamBinding, null, constructorArguments, CultureInfo.InvariantCulture); }
            catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        if (command is Delegate callback) command = new CallQueuedClosure(callback);
        if (command is not Queueable first) throw new InvalidOperationException("The first chained command must derive from Queueable.");
        if (Arr.Truthy(Connection)) { first.ChainConnection = Connection; first.OnConnection(Arr.Truthy(first.Connection) ? first.Connection : Connection); }
        if (Arr.Truthy(Queue)) { first.ChainQueue = Queue; first.OnQueue(Arr.Truthy(first.Queue) ? first.Queue : Queue); }
        if (Arr.Truthy(Delay)) first.WithDelay(first.Delay ?? Delay);
        first.Chain(Chain); first.ChainCatchCallbacks = CatchCallbacks();
        return (dispatcher ?? services.GetRequiredService<BusDispatcher>()).Dispatch(command);
    }
    public object? DispatchIf(object? condition) => Arr.Truthy(Resolve(condition)) ? Dispatch() : null;
    public object? DispatchUnless(object? condition) => Arr.Truthy(Resolve(condition)) ? null : Dispatch();
    private static object? Resolve(object? condition) => condition is Delegate callback ? BatchCallbacks.Invoke(callback, []) : condition;
}
