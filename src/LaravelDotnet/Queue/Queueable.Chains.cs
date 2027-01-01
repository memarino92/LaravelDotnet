using LaravelDotnet.Bus;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public abstract partial class Queueable
{
    public IQueueCommandSnapshot[] Chained { get; set; } = [];
    public Delegate[] ChainCatchCallbacks { get; set; } = [];
    public Queueable Chain(IEnumerable<object?> jobs, IQueueCommandSerializer? serializer = null)
    { Chained = Prepare(jobs).Select(job => (serializer ?? new QueueCommandSerializer()).Capture(AsCommand(job))).ToArray(); return this; }
    public Queueable AppendToChain(object? jobs, IQueueCommandSerializer? serializer = null)
    { Chained = [.. Chained, .. Prepare(PendingBatch.Wrap(jobs)).Select(job => (serializer ?? new QueueCommandSerializer()).Capture(AsCommand(job)))]; return this; }
    public Queueable PrependToChain(object? jobs, IQueueCommandSerializer? serializer = null)
    { Chained = [.. Prepare(PendingBatch.Wrap(jobs)).Select(job => (serializer ?? new QueueCommandSerializer()).Capture(AsCommand(job))), .. Chained]; return this; }
    internal static IEnumerable<object> Prepare(IEnumerable<object?> jobs) => jobs.Where(Arr.Truthy).Select(job => job switch
    {
        PendingBatch batch => (object)new ChainedBatch(batch),
        Array array => Prepare(array.Cast<object?>()).ToArray(),
        Collection collection => new Collection(Prepare(collection.All().Values)),
        _ => job!,
    });
    internal static object AsCommand(object job) => job is Delegate callback ? new CallQueuedClosure(callback) : job is PendingBatch batch ? new ChainedBatch(batch) : job;
    public void DispatchNextJobInChain(IServiceProvider services)
    {
        if (PrepareNextJobInChain(services) is { } next) services.GetRequiredService<BusDispatcher>().Dispatch(next);
    }
    internal Queueable? PrepareNextJobInChain(IServiceProvider services)
    {
        if (Chained.Length == 0) return null;
        var next = Chained[0] is IServiceAwareQueueCommandSnapshot scoped ? scoped.Restore(services) : Chained[0].Restore(); Chained = Chained[1..];
        if (next is not Queueable options) throw new InvalidOperationException("A chained command must derive from Queueable.");
        options.Chained = Chained.ToArray(); options.OnConnection(Arr.Truthy(options.Connection) ? options.Connection : ChainConnection);
        options.OnQueue(Arr.Truthy(options.Queue) ? options.Queue : ChainQueue);
        options.ChainConnection = ChainConnection; options.ChainQueue = ChainQueue; options.ChainCatchCallbacks = ChainCatchCallbacks.ToArray();
        return options;
    }
    public void InvokeChainCatchCallbacks(Exception? error, IServiceProvider? services = null)
    {
        foreach (var callback in ChainCatchCallbacks) InvokeChainCatchCallback(callback, error, services);
    }
    internal static void InvokeChainCatchCallback(Delegate callback, Exception? error, IServiceProvider? services)
    {
        var handler = callback.GetInvocationList().Length == 1 && callback.Target is NamedChainCatchCallback named && callback.Method.Name == nameof(NamedChainCatchCallback.Invoke)
            ? (services ?? throw new InvalidOperationException("A named chain catch callback requires the consuming service provider.")).GetRequiredService<IChainCatchCallbackRegistry>().Resolve(named.Name, services!) : callback;
        BatchCallbacks.InvokeAndWait(handler, [error]);
    }
}

public sealed class CallQueuedClosure(Delegate callback) : Queueable, IShouldQueue, IBatchable, IInteractsWithQueue
{
    public Delegate Closure { get; } = callback ?? throw new ArgumentNullException(nameof(callback));
    public string? BatchId { get; set; }
    public BatchFake? FakeBatch { get; set; }
    public QueueJob? Job { get; set; }
    public string? Name { get; set; }
    public bool DeleteWhenMissingModels { get; set; } = true;
    public CallQueuedClosure WithName(string? name) { Name = name; return this; }
    public Delegate[] FailureCallbacks { get; set; } = [];
    public CallQueuedClosure OnFailure(Delegate action) { ArgumentNullException.ThrowIfNull(action); FailureCallbacks = [.. FailureCallbacks, action]; return this; }
    public object? Handle(IServiceProvider services)
    {
        var arguments = Closure.Method.GetParameters().Select(parameter => parameter.Name == "job" || parameter.ParameterType.IsInstanceOfType(this)
            ? (object?)this : services.GetService(parameter.ParameterType) ?? (parameter.HasDefaultValue ? parameter.DefaultValue : ActivatorUtilities.GetServiceOrCreateInstance(services, parameter.ParameterType))).ToArray();
        return BatchCallbacks.Invoke(Closure, arguments);
    }
    public void Failed(Exception? error) { foreach (var action in FailureCallbacks) BatchCallbacks.InvokeAndWait(action, [error]); }
    public string DisplayName() => (Name is null ? "" : Name + " - ") + $"Closure ({Closure.Method.DeclaringType?.FullName}.{Closure.Method.Name})";
}

public sealed class ChainedBatch : Queueable, IShouldQueue, IBatchable, IInteractsWithQueue
{
    public ChainedBatch(PendingBatch batch)
    { Jobs = Prepare(batch.Jobs).ToArray(); Name = batch.Name; Options = Arr.CopyMap(batch.Options); OnQueue(batch.Queue()); OnConnection(batch.Connection()); }
    internal ChainedBatch(object[] jobs, string name, Dictionary<string, object?> options, string? batchId, IQueueCommandCodec codec)
    { Jobs = jobs; Name = name; Options = options; BatchId = batchId; RuntimeCodec = codec; }
    [field: NonSerialized] internal IQueueCommandCodec? RuntimeCodec { get; }
    public object[] Jobs { get; }
    public string Name { get; }
    public Dictionary<string, object?> Options { get; }
    public string? BatchId { get; set; }
    public BatchFake? FakeBatch { get; set; }
    public QueueJob? Job { get; set; }
    public void Handle(IServiceProvider services)
    {
        var pending = new PendingBatch(services, Jobs) { Name = Name, Options = Arr.CopyMap(Options) };
        if (Arr.Truthy(Queue)) pending.OnQueue(Queue); if (Arr.Truthy(Connection)) pending.OnConnection(Connection!);
        if (RuntimeCodec is { } codec)
        {
            DurableBatchContinuation.Attach(this, pending, codec, services); pending.Dispatch(); return;
        }
        foreach (var callback in ChainCatchCallbacks)
            pending.Catch((Action<Batch, Exception?>)((batch, error) => { if (!batch.AllowsFailures()) InvokeChainCatchCallback(callback, error, batch.RuntimeServices); }));
        if (Chained.Length > 0)
        {
            // The remainder is dispatched by the batch's final callback rather than this wrapper's queue completion.
            var remainder = new ChainRemainder { Chained = Chained, ChainConnection = ChainConnection, ChainQueue = ChainQueue, ChainCatchCallbacks = ChainCatchCallbacks };
            pending.Finally((Action<Batch>)remainder.Resume); Chained = [];
        }
        pending.Dispatch();
    }
    private sealed class ChainRemainder : Queueable { public void Resume(Batch batch) { if (!batch.Cancelled()) DispatchNextJobInChain(batch.RuntimeServices); } }
}
