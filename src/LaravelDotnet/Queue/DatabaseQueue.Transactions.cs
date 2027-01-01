using System.Data.Common;
using System.Reflection;
using LaravelDotnet.Database;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public partial class DatabaseQueue
{
    private DbTransaction? ActiveTransaction => DatabaseTransactions.CurrentTransaction(database);
    private bool ShouldDefer(object command)
    {
        var type = command.GetType();
        var configured = type.GetProperty("AfterCommit", BindingFlags.Public | BindingFlags.Instance)?.GetValue(command) ?? type.GetField("AfterCommit", BindingFlags.Public | BindingFlags.Instance)?.GetValue(command);
        return command is IShouldQueueAfterCommit ? configured is not false : configured is null ? dispatchAfterCommit : Arr.Truthy(configured);
    }
    private bool CanDefer => transactions is not null || ActiveTransaction is not null;
    private long? EnqueuePrepared(object command, string? requestedQueue, string raw, object? delay)
    {
        long Send()
        {
            events?.DispatchEvent(new Events.JobQueueing(ConnectionName, requestedQueue, command, raw, delay is null ? null : SecondsUntil(delay)));
            var id = InsertPayload(GetQueue(requestedQueue), raw, StorageDelay(delay), 0, ActiveTransaction, AbsoluteAvailability(delay));
            events?.DispatchEvent(new Events.JobQueued(ConnectionName, requestedQueue, id, command, raw, delay is null ? null : SecondsUntil(delay))); return id;
        }
        if (!ShouldDefer(command)) return Send();
        if (ActiveTransaction is not null && DatabaseTransactions.TryDefer(database, () => Send(), RollbackAction(command))) return null;
        if (transactions is not null)
        {
            var rollback = RollbackAction(command); if (rollback is not null) transactions.AddCallbackForRollback(rollback);
            return (long?)transactions.AddCallback(() => Send());
        }
        return Send();
    }
    private Action? RollbackAction(object command)
    {
        var uniqueOwner = command is Queueable options ? options.UniqueLockOwner : null;
        var debounceOwner = command is Queueable debounced ? debounced.DebounceOwner : null;
        var unique = QueueUniqueness.IsUnique(command) && uniqueOwner != "" ? services?.GetRequiredService<IUniqueJobLock>() ?? throw new InvalidOperationException("Deferred unique jobs require queue services with IUniqueJobLock.") : null;
        var debounce = Arr.Truthy(debounceOwner) ? services?.GetRequiredService<LaravelDotnet.Bus.DebounceLock>() ?? throw new InvalidOperationException("Deferred debounced jobs require queue services with DebounceLock.") : null;
        if (unique is null && debounce is null) return null;
        return () =>
        {
            unique?.Release(command);
            if (debounce is not null) debounce.Release(command, debounceOwner!);
        };
    }
}
