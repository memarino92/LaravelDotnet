using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using LaravelDotnet.Bus;
using LaravelDotnet.Events;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public delegate IReadOnlyDictionary<string, object?> QueuePayloadHook(string? connection, string? queue, IReadOnlyDictionary<string, object?> payload);

/// <summary>Executes jobs synchronously, preserving queue job state and lifecycle events.</summary>
public partial class SyncQueue(IServiceProvider services, bool dispatchAfterCommit = false, EventDispatcher? events = null,
    IQueueTransactions? transactions = null, IQueueCommandSerializer? serializer = null, TimeProvider? clock = null) : IQueue, IQueueConnection
{
    private readonly IQueueCommandSerializer commandSerializer = serializer ?? new QueueCommandSerializer();
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private sealed record Handler(Type Type, string Method, object? Data);
    public string? ConnectionName { get; set; }
    public IServiceProvider Services => services;
    public static void CreatePayloadUsing(QueuePayloadHook? callback) => QueuePayloadHooks.Register(callback);
    public virtual object? Push(object command, string? queue = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command is Type type) command = new Handler(type, "Fire", "");
        if (ShouldDefer(command) && transactions is not null)
        {
            var skipUniqueRelease = command is Queueable { UniqueLockOwner: "" };
            if (QueueUniqueness.IsUnique(command)) transactions.AddCallbackForRollback(() =>
            {
                if (skipUniqueRelease) return;
                services.GetRequiredService<IUniqueJobLock>().Release(command);
            });
            var context = services.GetService<QueueDispatchContext>(); var captured = context?.CaptureHidden();
            return transactions.AddCallback(() => context is null ? Execute(command, queue) : context.Run(captured!, () => Execute(command, queue)));
        }
        return Execute(command, queue);
    }
    public object? PushHandler<T>() where T : class => Push(new Handler(typeof(T), "Fire", ""));
    public object? PushHandler<T>(object? data, string? queue = null, string method = "Fire") where T : class => PushHandler(typeof(T), data, queue, method);
    public object? PushHandler(Type type, object? data, string? queue = null, string method = "Fire") => Push(new Handler(type, method, data), queue);
    public object? Later(object delay, object command, string? queue = null) => Push(command, queue);
    public object? PushOn(string queue, object command) => Push(command, queue);
    public object? LaterOn(string queue, object delay, object command) => Push(command, queue);
    public void Bulk(IEnumerable<object> commands, string? queue = null) { foreach (var command in commands) Push(command, queue); }
    void IQueue.Bulk(IReadOnlyList<object> commands, string? queue) => Bulk(commands, queue);
    public long Size(string? queue = null) => 0;
    public long PendingSize(string? queue = null) => 0;
    public long DelayedSize(string? queue = null) => 0;
    public long ReservedSize(string? queue = null) => 0;
    public long TotalSize() => 0;
    public long TotalPendingSize() => 0;
    public long TotalDelayedSize() => 0;
    public long TotalReservedSize() => 0;
    public long? CreationTimeOfOldestPendingJob(string? queue = null) => null;
    public Collection PendingJobs(string? queue = null) => new();
    public Collection DelayedJobs(string? queue = null) => new();
    public Collection ReservedJobs(string? queue = null) => new();
    public Collection AllPendingJobs() => new();
    public Collection AllDelayedJobs() => new();
    public Collection AllReservedJobs() => new();
    public object? Pop(string? queue = null) => null;
    public object? PushRaw(string payload, string? queue = null, IReadOnlyDictionary<string, object?>? options = null) => null;
    private bool ShouldDefer(object command)
    {
        var configured = Read(command, "AfterCommit");
        return command is IShouldQueueAfterCommit ? configured is not false : configured is null ? dispatchAfterCommit : Arr.Truthy(configured);
    }
    private object? Execute(object command, string? requestedQueue)
    {
        var (payload, snapshot, handler) = CreatePayload(command, requestedQueue);
        var raw = JsonSerializer.Serialize(payload, new JsonSerializerOptions { IncludeFields = true });
        var body = (Dictionary<string, object?>)JsonData.Decode(raw)!;
        QueueJob? job = null;
        job = new QueueJob(body, raw, ConnectionName, error =>
        {
            if (handler is null)
            {
                Run(() => (services.GetService<CallQueuedHandler>() ?? new CallQueuedHandler(services)).FailedAsync(snapshot!, error, job));
                return;
            }
            var target = Resolve(handler.Type); job!.ResolvedJob = target;
            if (target.GetType().GetMethod("Failed", BindingFlags.Instance | BindingFlags.Public) is { } failed)
                Run(() => Invoke(target, failed, [job.Payload["data"], error, job.Payload["uuid"], job]));
        }, failed => services.GetRequiredService<EventDispatcher>().DispatchEvent(failed));
        Exception? failure = null; double? duration = null;
        try
        {
            events?.DispatchEvent(new JobProcessing(ConnectionName, job));
            var started = time.GetTimestamp();
            try
            {
                if (handler is not null)
                {
                    var target = Resolve(handler.Type); job.ResolvedJob = target;
                    var method = target.GetType().GetMethod(handler.Method, BindingFlags.Public | BindingFlags.Instance) ?? throw new InvalidOperationException($"No public {handler.Method} handler.");
                    Run(() => Invoke(target, method, [job, job.Payload["data"]]));
                }
                else
                {
                    Run(() => (services.GetService<CallQueuedHandler>() ?? new CallQueuedHandler(services)).CallAsync(job, snapshot!));
                }
            }
            finally { duration = Math.Round(time.GetElapsedTime(started).TotalMilliseconds, 2, MidpointRounding.AwayFromZero); }
            events?.DispatchEvent(new JobProcessed(ConnectionName, job, duration));
        }
        catch (Exception error)
        {
            failure = error; events?.DispatchEvent(new JobExceptionOccurred(ConnectionName, job, error)); job.Fail(error); throw;
        }
        finally { events?.DispatchEvent(new JobAttempted(ConnectionName, job, failure, duration)); }
        return 0;
    }
    private static void Run(Func<object?> callback)
    {
        var context = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            var result = callback();
            if (result is Task task) task.GetAwaiter().GetResult();
            else if (result is ValueTask valueTask) valueTask.GetAwaiter().GetResult();
            else if (result is not null && result.GetType().IsGenericType && result.GetType().GetGenericTypeDefinition() == typeof(ValueTask<>))
                ((Task)Invoke(result, result.GetType().GetMethod("AsTask")!, [])!).GetAwaiter().GetResult();
        }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
    }
    private object Resolve(Type type) => ActivatorUtilities.GetServiceOrCreateInstance(services, type);
    private static object? Invoke(object target, MethodInfo method, object?[] supplied)
    {
        var parameters = method.GetParameters();
        var arguments = new object?[parameters.Length];
        for (var index = 0; index < arguments.Length; index++) arguments[index] = index < supplied.Length ? supplied[index] : parameters[index].HasDefaultValue ? parameters[index].DefaultValue : throw new InvalidOperationException("Not enough queue handler arguments.");
        try { return method.Invoke(target, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
    private static object? Read(object command, string name) => command.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(command) ?? command.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(command);
    private (Dictionary<string, object?> Payload, IQueueCommandSnapshot? Snapshot, Handler? Handler) CreatePayload(object command, string? queue)
    {
        var handler = command as Handler;
        var type = handler?.Type ?? command.GetType();
        var name = type.FullName ?? type.Name;
        object? data = handler is not null ? handler.Data : new Dictionary<string, object?> { ["commandName"] = command, ["command"] = command, ["batchId"] = Read(command, "BatchId") };
        var payload = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["uuid"] = Guid.NewGuid().ToString(), ["displayName"] = handler is null && type.GetMethod("DisplayName", Type.EmptyTypes) is { } display ? Invoke(command, display, []) : name,
            ["job"] = handler is null ? "LaravelDotnet.Queue.Command" : name + "@" + handler.Method,
            ["maxTries"] = handler is null ? Read(command, "Tries") : null, ["maxExceptions"] = handler is null ? Read(command, "MaxExceptions") : null,
            ["failOnTimeout"] = handler is null && Read(command, "FailOnTimeout") is true,
            ["backoff"] = handler is null ? Read(command, "Backoff") : null, ["timeout"] = handler is null ? Read(command, "Timeout") : null,
            ["data"] = data, ["createdAt"] = time.GetUtcNow().ToUnixTimeSeconds()
        };
        if (handler is null)
        {
            payload["countCrashesAsExceptions"] = Read(command, "CountCrashesAsExceptions") is true;
            payload["retryUntil"] = GetJobExpiration(command); payload["deleteWhenMissingModels"] = QueueConfiguration.DeleteWhenMissingModels(command) ?? false;
        }
        if (services.GetService<QueueDispatchContext>() is { } dispatchContext)
            payload["hiddenContext"] = dispatchContext.CaptureHidden();
        QueuePayloadHooks.Apply(ConnectionName, queue, payload);
        IQueueCommandSnapshot? snapshot = null;
        if (handler is null)
        {
            snapshot = commandSerializer.Capture(command);
            var values = payload["data"] as Dictionary<string, object?> ?? (payload["data"] is IReadOnlyDictionary<string, object?> map ? new(map) : throw new ArgumentException("Object queue payload data must be a dictionary."));
            values.Remove("commandEncrypted");
            if (QueueCommandEncryption.ShouldEncrypt(command) && services.GetService<LaravelDotnet.Encryption.IEncrypter>() is { } encryption)
            {
                snapshot = QueueCommandEncryption.Protect(snapshot, encryption); values["commandEncrypted"] = true;
            }
            values["commandName"] = name; values["command"] = snapshot.Body; payload["data"] = values;
        }
        payload["delay"] = null;
        return (payload, snapshot, handler);
    }
}
