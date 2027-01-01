using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace LaravelDotnet.Queue;

public sealed partial class RedisQueue
{
    public string? Push(string handler) => Enqueue(handler, "", null, null);
    public string? Push(string handler, object? data, string? queue = null) => Enqueue(handler, data, queue, null);
    public string? Later(object delay, string handler) => Enqueue(handler, "", null, delay);
    public string? Later(object delay, string handler, object? data, string? queue = null) => Enqueue(handler, data, queue, delay);
    public string? PushCommand(object command, string? queue = null) => Enqueue(Queueable.AsCommand(command), "", queue, null);
    public string? LaterCommand(object delay, object command, string? queue = null) => Enqueue(Queueable.AsCommand(command), "", queue, delay);
    object? IQueue.Push(object command, string? queue) => PushCommand(command, queue);
    object? IQueue.Later(object delay, object command, string? queue) => LaterCommand(delay, command, queue);
    void IQueue.Bulk(IReadOnlyList<object> commands, string? queue) => BulkCommands(commands, queue);
    private bool ShouldDefer(object command) => transactions is not null && (command is IShouldQueueAfterCommit ? Read(command, "AfterCommit") is not false : Read(command, "AfterCommit") is { } value ? Arr.Truthy(value) : options.AfterCommit);
    private void RegisterRollback(object command)
    {
        var uniqueOwner = (command as Queueable)?.UniqueLockOwner; var debounceOwner = (command as Queueable)?.DebounceOwner;
        if (QueueUniqueness.IsUnique(command) && uniqueOwner != "") transactions!.AddCallbackForRollback(() =>
            (services ?? throw new InvalidOperationException("Deferred unique jobs require queue services.")).GetRequiredService<IUniqueJobLock>().Release(command));
        if (Arr.Truthy(debounceOwner)) transactions!.AddCallbackForRollback(() =>
            (services ?? throw new InvalidOperationException("Deferred debounced jobs require queue services.")).GetRequiredService<LaravelDotnet.Bus.DebounceLock>().Release(command, debounceOwner!));
    }
    private string? Send(object command, string payload, string? queue, object? delay, Action? store = null)
    {
        events?.DispatchEvent(new Events.JobQueueing(ConnectionName, queue, command, payload, delay is null ? null : SecondsUntil(delay)));
        string? id;
        if (store is not null) { store(); id = PayloadId(payload); }
        else id = delay is null ? PushRaw(payload, queue) : LaterRaw(delay, payload, queue);
        events?.DispatchEvent(new Events.JobQueued(ConnectionName, queue, id, command, payload, delay is null ? null : SecondsUntil(delay))); return id;
    }
    private string? Enqueue(object command, object? data, string? queue, object? delay)
    {
        var payload = CreatePayload(command, data, queue, delay);
        if (!ShouldDefer(command)) return Send(command, payload, queue, delay);
        RegisterRollback(command); return (string?)transactions!.AddCallback(() => Send(command, payload, queue, delay));
    }
    public void Bulk(IReadOnlyList<string> handlers) => BulkPrepared(handlers.Cast<object>().ToArray(), "", null);
    public void Bulk(IReadOnlyList<string> handlers, object? data, string? queue = null) => BulkPrepared(handlers.Cast<object>().ToArray(), data, queue);
    public void BulkCommands(IReadOnlyList<object> commands, string? queue = null) => BulkPrepared(commands, "", queue);
    private void BulkPrepared(IReadOnlyList<object> commands, object? data, string? queue)
    {
        ArgumentNullException.ThrowIfNull(commands); var key = GetQueueRedisKey(queue); var payloads = new List<string>();
        var transaction = IsClusterConnection ? null : database.CreateTransaction(); var tasks = new List<Task>(); var building = true;
        void QueueCommand(object command, string payload, object? delay)
        {
            Send(command, payload, queue, delay, () =>
            {
                if (transaction is not null) tasks.Add(delay is null
                    ? transaction.ScriptEvaluateAsync(RedisQueueLua.Push, [key, key + ":notify"], [payload])
                    : transaction.ScriptEvaluateAsync(RedisQueueLua.Later, [key + ":delayed"], [AvailableAt(delay), payload]));
                else payloads.Add(payload);
            });
        }
        foreach (var value in commands)
        {
            var command = Queueable.AsCommand(value); var delay = command is string ? null : QueueConfiguration.Delay(command);
            if (transaction is null && (delay is not null || ShouldDefer(command))) { Enqueue(command, data, queue, delay); continue; }
            var payload = CreatePayload(command, data, queue, delay);
            if (!ShouldDefer(command)) QueueCommand(command, payload, delay);
            else
            {
                RegisterRollback(command);
                transactions!.AddCallback(() => { if (building) { QueueCommand(command, payload, delay); return PayloadId(payload); } return Send(command, payload, queue, delay); });
            }
        }
        building = false;
        if (transaction is not null)
        {
            if (!transaction.Execute()) throw new InvalidOperationException("The Redis bulk transaction did not execute.");
            Task.WhenAll(tasks).GetAwaiter().GetResult();
        }
        else foreach (var chunk in payloads.Chunk(1000)) database.ScriptEvaluate(RedisQueueLua.BulkPush, [key, key + ":notify"], chunk.Select(value => (RedisValue)value).ToArray());
    }
}
