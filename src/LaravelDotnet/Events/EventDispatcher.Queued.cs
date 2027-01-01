using System.Reflection;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Events;

public sealed partial class EventDispatcher
{
    private object? QueueListener<TEvent, TListener>(TEvent message) where TEvent : class where TListener : class, IEventListener<TEvent>
    {
        var provider = services ?? throw new InvalidOperationException("Queued listeners require a service provider.");
        var copied = message is ICloneable cloneable ? cloneable.Clone() : typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(message, null);
        if (copied is not TEvent captured) throw new InvalidOperationException("An event clone must preserve its event type.");
        var listener = Resolve<TListener>();
        if (QueuedListenerInvocation.TryInvoke(listener, "ShouldQueue", captured, out var selected) && !Arr.Truthy(selected)) return null;
        var debounceFor = QueueConfiguration.DebounceFor(listener);
        if (debounceFor is not null && listener is IShouldBeUnique)
            throw new InvalidOperationException("A debounced listener cannot also implement ShouldBeUnique.");
        if (listener.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance).Any(method => method.Name is "Deduplicator" or "DeduplicationId")
            || listener.GetType().GetProperty("Deduplicator", BindingFlags.Public | BindingFlags.Instance)?.GetValue(listener) is not null
            || listener.GetType().GetField("Deduplicator", BindingFlags.Public | BindingFlags.Instance)?.GetValue(listener) is not null)
            throw new NotSupportedException("Queued listener deduplication callbacks are not supported yet.");
        var bus = provider.GetRequiredService<BusDispatcher>();
        object? Option(string method, Func<object?> fallback) => QueuedListenerInvocation.TryInvoke(listener, method, captured, out var value) ? value : fallback();
        object? Property(string name) => listener.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(listener) ?? listener.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(listener);
        int? Integer(object? value) => value is null ? null : Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
        var expiration = QueuedListenerInvocation.TryInvoke(listener, "RetryUntil", captured, out var deadline) ? deadline
            : listener.GetType().GetCustomAttribute<RetryForAttribute>(inherit: true) is { } retry ? checked((provider.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow().ToUnixTimeSeconds() + retry.Seconds) : (object?)null;
        var command = new QueuedEventListener<TEvent, TListener>
        {
            Event = captured,
            Connection = QueueOption.Optional(Option("ViaConnection", () => QueueConfiguration.Connection(listener))) ?? bus.Routes.GetConnection(listener),
            Queue = QueueOption.Optional(Option("ViaQueue", () => QueueConfiguration.Queue(listener))) ?? bus.Routes.GetQueue(listener),
            Delay = Option("WithDelay", () => QueueConfiguration.Delay(listener)),
            AfterCommit = listener is IShouldQueueAfterCommit ? true : Property("AfterCommit") is { } commit ? Arr.Truthy(commit) : null,
            Tries = Integer(QueueConfiguration.Tries(listener)), MaxExceptions = Integer(QueueConfiguration.MaxExceptions(listener)), Timeout = Integer(QueueConfiguration.Timeout(listener)),
            Backoff = Option("Backoff", () => QueueConfiguration.Backoff(listener)),
            RetryUntil = expiration switch { null => null, DateTimeOffset date => date.ToUnixTimeSeconds(), DateTime date => new DateTimeOffset(date).ToUnixTimeSeconds(), _ => Convert.ToInt64(expiration, System.Globalization.CultureInfo.InvariantCulture) },
            FailOnTimeout = Arr.Truthy(QueueConfiguration.FailOnTimeout(listener)), CountCrashesAsExceptions = Arr.Truthy(QueueConfiguration.CountCrashesAsExceptions(listener)),
            DeleteWhenMissingModels = Arr.Truthy(QueueConfiguration.DeleteWhenMissingModels(listener)), ShouldBeEncrypted = listener is IShouldBeEncrypted,
            ShouldBeUnique = listener is IShouldBeUnique, ShouldBeUniqueUntilProcessing = listener is IShouldBeUniqueUntilProcessing,
            MessageGroup = QueueOption.Optional(Option("MessageGroup", () => Property("MessageGroup")))
        };
        if (debounceFor is not null)
        {
            command.DebounceId = DataString.Read(Option("DebounceId", () => Property("DebounceId")), false) ?? "";
            ((IQueueRuntimeAwareCommand)command).SetQueueServices(provider);
            var lease = provider.GetRequiredService<DebounceLock>().Acquire(command, Convert.ToInt32(debounceFor, System.Globalization.CultureInfo.InvariantCulture), listener.GetType().GetCustomAttribute<DebounceForAttribute>(inherit: true)?.MaxWait);
            command.DebounceOwner = lease.Owner;
            if (command.Delay is null) command.WithDelay(lease.MaxWaitExceeded ? 0 : debounceFor);
        }
        if (!command.ShouldBeUnique) { bus.DispatchToQueue(command); return null; }
        command.UniqueId = DataString.Read(Option("UniqueId", () => Property("UniqueId")), false) ?? "";
        var duration = Option("UniqueFor", () => QueueConfiguration.UniqueFor(listener)); command.UniqueFor = duration is null ? null : Convert.ToDouble(duration, System.Globalization.CultureInfo.InvariantCulture);
        ((IQueueRuntimeAwareCommand)command).SetQueueServices(provider);
        var unique = provider.GetRequiredService<UniqueLock>();
        if (!unique.Acquire(command)) return null;
        try
        {
            var context = provider.GetService<QueueDispatchContext>();
            if (context is null) bus.DispatchToQueue(command);
            else
            {
                var hidden = context.CaptureHidden();
                hidden["laravel_unique_job_cache_store"] = provider.GetRequiredService<LaravelDotnet.Cache.CacheStoreRegistry>().FindName(unique.SelectStore(command));
                hidden["laravel_unique_job_key"] = UniqueLock.GetKey(command); hidden["laravel_unique_job_lock_owner"] = command.UniqueLockOwner;
                context.Run(hidden, () => bus.DispatchToQueue(command));
            }
        }
        catch { unique.Release(command); throw; }
        return null;
    }
}
