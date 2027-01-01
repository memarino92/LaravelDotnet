using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed partial class BeanstalkdQueue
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
    public void Bulk(IReadOnlyList<string> handlers) => Bulk(handlers, "");
    public void Bulk(IReadOnlyList<string> handlers, object? data, string? queue = null)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        foreach (var handler in handlers) Enqueue(handler, data, queue, null);
    }
    public void BulkCommands(IReadOnlyList<object> commands, string? queue = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        foreach (var value in commands)
        {
            var command = Queueable.AsCommand(value);
            Enqueue(command, "", queue, command is string ? null : QueueConfiguration.Delay(command));
        }
    }
    private bool ShouldDefer(object command) => transactions is not null && (command is IShouldQueueAfterCommit ? Read(command, "AfterCommit") is not false : Read(command, "AfterCommit") is { } value ? Arr.Truthy(value) : options.AfterCommit);
    private void RegisterRollback(object command)
    {
        var uniqueOwner = (command as Queueable)?.UniqueLockOwner; var debounceOwner = (command as Queueable)?.DebounceOwner;
        if (QueueUniqueness.IsUnique(command) && uniqueOwner != "") transactions!.AddCallbackForRollback(() =>
            (services ?? throw new InvalidOperationException("Deferred unique jobs require queue services.")).GetRequiredService<IUniqueJobLock>().Release(command));
        if (Arr.Truthy(debounceOwner)) transactions!.AddCallbackForRollback(() =>
            (services ?? throw new InvalidOperationException("Deferred debounced jobs require queue services.")).GetRequiredService<LaravelDotnet.Bus.DebounceLock>().Release(command, debounceOwner!));
    }
    private string? Enqueue(object command, object? data, string? queue, object? delay)
    {
        var payload = CreatePayload(command, data, queue, delay);
        string Send()
        {
            events?.DispatchEvent(new Events.JobQueueing(ConnectionName, queue, command, payload, delay is null ? null : SecondsUntil(delay)));
            var id = Store(payload, queue, delay is null ? 0 : SecondsUntil(delay));
            events?.DispatchEvent(new Events.JobQueued(ConnectionName, queue, id, command, payload, delay is null ? null : SecondsUntil(delay)));
            return id;
        }
        if (!ShouldDefer(command)) return Send();
        RegisterRollback(command); return (string?)transactions!.AddCallback(Send);
    }
}
