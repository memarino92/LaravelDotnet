using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Events;

public interface IQueuedEventListener
{
    Type ListenerType { get; }
    object EventObject { get; }
}

/// <summary>A typed, explicitly registered queue command that resolves its listener in the consuming scope.</summary>
public sealed class QueuedEventListener<TEvent, TListener> : Queueable, IShouldQueue, IInteractsWithQueue, IQueueMiddlewareProvider, IQueueRuntimeAwareCommand, IQueueFailureCallback, IQueuedEventListener, IQueueUniqueness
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
    [JsonIgnore] public QueueJob? Job { get; set; }
    [JsonIgnore] public Type ListenerType => typeof(TListener);
    object IQueuedEventListener.EventObject => Event;
    public string DisplayName() => typeof(TListener).FullName ?? typeof(TListener).Name;

    void IQueueRuntimeAwareCommand.SetQueueServices(IServiceProvider services) { executionServices = services; listener = null; }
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
        if (current is IQueueMiddlewareProvider provider) return provider.GetMiddleware();
        if (!QueuedListenerInvocation.TryInvoke(current, "Middleware", Event, out var result)) return [];
        return result is IEnumerable values ? values.Cast<object?>() : throw new InvalidOperationException("Listener Middleware() must return middleware stages.");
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
        where TEvent : class where TListener : class, IEventListener<TEvent> => codec.RegisterJson<QueuedEventListener<TEvent, TListener>>(alias, options);
}
