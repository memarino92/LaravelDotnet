using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Events;

public interface IQueuedEventListener
{
    Type ListenerType { get; }
    object EventObject { get; }
}

/// <summary>A typed, explicitly registered queue command that resolves its listener in the consuming scope.</summary>
public sealed class QueuedEventListener<TEvent, TListener> : Queueable, IShouldQueue, IInteractsWithQueue, IQueueMiddlewareProvider, IQueueRuntimeAwareCommand, IQueueFailureCallback, IQueuedEventListener, IQueueUniqueness, IJsonOnDeserialized, IDurableQueueCallbackCommand
    where TEvent : class where TListener : class, IEventListener<TEvent>
{
    [NonSerialized] private IServiceProvider? executionServices;
    [NonSerialized] private TListener? listener;
    public TEvent Event { get; set; } = null!;
    public int? Tries { get; set; }
    public int? MaxExceptions { get; set; }
    public int? Timeout { get; set; }
    public long? RetryUntil { get; set; }
    public object? Backoff { get; set; }
    public bool FailOnTimeout { get; set; }
    public bool CountCrashesAsExceptions { get; set; }
    public bool DeleteWhenMissingModels { get; set; }
    public bool ShouldBeEncrypted { get; set; }
    public string UniqueId { get; set; } = "";
    public double? UniqueFor { get; set; }
    public string DebounceId { get; set; } = "";
    public bool ShouldBeUnique { get; set; }
    public bool ShouldBeUniqueUntilProcessing { get; set; }
    public string? DeduplicatorKind { get; set; }
    public string? DeduplicatorName { get; set; }
    public JsonElement? DeduplicatorState { get; set; }
    [JsonIgnore] public QueueJob? Job { get; set; }
    [JsonIgnore] public Type ListenerType => typeof(TListener);
    object IQueuedEventListener.EventObject => Event;
    public string DisplayName() => typeof(TListener).FullName ?? typeof(TListener).Name;

    void IQueueRuntimeAwareCommand.SetQueueServices(IServiceProvider services)
    {
        if (!ReferenceEquals(executionServices, services)) listener = null;
        executionServices = services;
    }
    internal void ConfigureDeduplicator(TListener candidate, IServiceProvider services)
    {
        executionServices = services; listener = candidate;
        if (QueuedListenerInvocation.TryInvoke(candidate, "Deduplicator", Event, out var callback))
        {
            if (callback is null) return;
            if (callback is not Delegate value) throw new InvalidOperationException("Listener Deduplicator must return a delegate or null.");
            if (value.Target is NamedQueueDeduplicator named && value.GetInvocationList().Length == 1)
            {
                DeduplicatorKind = "named"; DeduplicatorName = named.Name; DeduplicatorState = named.State;
                Deduplicator = new QueueDeduplicator(InvokeBoundDeduplicator);
            }
            else Deduplicator = value;
        }
        else if (typeof(TListener).GetMethods(BindingFlags.Public | BindingFlags.Instance).Any(method => method.Name == "DeduplicationId"))
        {
            DeduplicatorKind = "listener-method"; Deduplicator = new QueueDeduplicator(InvokeBoundDeduplicator);
        }
    }
    public Delegate? GetDeduplicator(IServiceProvider services)
    {
        ((IQueueRuntimeAwareCommand)this).SetQueueServices(services); return Deduplicator;
    }
    private object? InvokeBoundDeduplicator(string payload, string? queue)
    {
        if (DeduplicatorKind == "named") return (executionServices ?? throw new InvalidOperationException("A deduplicator requires its service scope."))
            .GetRequiredService<IQueueDeduplicatorRegistry>().Invoke(DeduplicatorName ?? throw new InvalidOperationException("A deduplicator name is required."), executionServices, DeduplicatorState ?? JsonSerializer.SerializeToElement<object?>(null), payload, queue);
        if (DeduplicatorKind != "listener-method") throw new InvalidOperationException("Unknown listener deduplicator binding.");
        var method = typeof(TListener).GetMethod("DeduplicationId", BindingFlags.Public | BindingFlags.Instance, [typeof(string), typeof(string)])
            ?? throw new InvalidOperationException("Listener DeduplicationId must accept payload and queue strings.");
        return QueuedListenerInvocation.Invoke(Resolve(), method, [payload, queue]);
    }
    void IJsonOnDeserialized.OnDeserialized()
    {
        if (DeduplicatorKind is null) return;
        if (DeduplicatorKind is not ("named" or "listener-method")) throw new JsonException("Unknown listener deduplicator binding.");
        Deduplicator = new QueueDeduplicator(InvokeBoundDeduplicator);
    }
    void IDurableQueueCallbackCommand.ValidateDurableCallbacks()
    {
        if (Deduplicator is null && DeduplicatorKind is null) return;
        if (Deduplicator is QueueDeduplicator callback && callback == new QueueDeduplicator(InvokeBoundDeduplicator) && DeduplicatorKind is "named" or "listener-method") return;
        throw new InvalidOperationException("Durable listener callbacks require QueueDeduplicators.Named or an application-owned custom command schema.");
    }
    private TListener Resolve()
    {
        listener ??= (executionServices ?? throw new InvalidOperationException("A queued listener requires its consuming service scope.")).GetRequiredService<TListener>();
        if (listener is IInteractsWithQueue aware) aware.Job = Job;
        return listener;
    }
    public object? Handle() => Resolve().Handle(Event);
    public object? UniqueVia() => QueuedListenerInvocation.TryInvoke(Resolve(), "UniqueVia", Event, out var store) ? store : null;
    public object? DebounceVia() => QueuedListenerInvocation.TryInvoke(Resolve(), "DebounceVia", Event, out var store) ? store : null;
    public IEnumerable<object?> GetMiddleware()
    {
        var current = Resolve();
        IEnumerable<object?> stages = [];
        if (current is IQueueMiddlewareProvider provider) stages = provider.GetMiddleware();
        else if (QueuedListenerInvocation.TryInvoke(current, "Middleware", Event, out var result))
            stages = result is IEnumerable values ? values.Cast<object?>() : throw new InvalidOperationException("Listener Middleware() must return middleware stages.");
        var configured = current.GetType().GetProperty("Middleware", BindingFlags.Public | BindingFlags.Instance)?.GetValue(current)
            ?? current.GetType().GetField("Middleware", BindingFlags.Public | BindingFlags.Instance)?.GetValue(current);
        return configured is IEnumerable extra ? stages.Concat(extra.Cast<object?>()) : stages;
    }
    async ValueTask IQueueFailureCallback.InvokeFailedAsync(Exception? error)
    {
        var current = Resolve(); var method = current.GetType().GetMethod("Failed", BindingFlags.Public | BindingFlags.Instance);
        if (method is null) return;
        var parameters = method.GetParameters(); var arguments = new object?[parameters.Length];
        for (var index = 0; index < arguments.Length; index++) arguments[index] = index switch { 0 => Event, 1 => error, _ when parameters[index].HasDefaultValue => parameters[index].DefaultValue, _ => throw new InvalidOperationException("Listener Failed accepts the event, exception and optional arguments.") };
        await CallQueuedHandler.AwaitResult(QueuedListenerInvocation.Invoke(current, method, arguments)).ConfigureAwait(false);
    }
}

internal static class QueuedListenerInvocation
{
    internal static object? Invoke(object target, MethodInfo method, object?[] arguments)
    {
        try { return method.Invoke(target, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
    internal static bool TryInvoke(object target, string name, object message, out object? result)
    {
        var methods = target.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(method => method.Name == name).ToArray();
        var method = methods.FirstOrDefault(method => method.GetParameters() is [var parameter] && parameter.ParameterType.IsInstanceOfType(message))
            ?? methods.FirstOrDefault(method => method.GetParameters().Length == 0);
        if (method is null) { if (methods.Length != 0) throw new InvalidOperationException($"Listener {name} must accept its event or no arguments."); result = null; return false; }
        result = Invoke(target, method, method.GetParameters().Length == 0 ? [] : [message]); return true;
    }
}

public static class QueuedListenerCodecExtensions
{
    public static RegisteredQueueCommandCodec RegisterQueuedListener<TEvent, TListener>(this RegisteredQueueCommandCodec codec, string alias, JsonSerializerOptions? options = null)
        where TEvent : class where TListener : class, IEventListener<TEvent>
    {
        var configuration = options is null ? new JsonSerializerOptions() : new JsonSerializerOptions(options);
        configuration.TypeInfoResolver = (configuration.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver()).WithAddedModifier(info =>
        {
            if (info.Type != typeof(QueuedEventListener<TEvent, TListener>)) return;
            for (var index = info.Properties.Count - 1; index >= 0; index--)
                if (info.Properties[index].AttributeProvider is PropertyInfo { DeclaringType: { } owner, Name: nameof(Queueable.Deduplicator) } && owner == typeof(Queueable)) info.Properties.RemoveAt(index);
        });
        return codec.RegisterJson<QueuedEventListener<TEvent, TListener>>(alias, configuration);
    }
}
