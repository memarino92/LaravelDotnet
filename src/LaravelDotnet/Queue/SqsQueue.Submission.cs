using System.Globalization;
using System.Text;
using Amazon.SQS;
using Amazon.SQS.Model;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed partial class SqsQueue
{
    public string? Push(string handler) => Push(handler, "");
    public string? Push(string handler, object? data, string? queue = null) => Sync(() => EnqueueAsync(handler, data, queue, null, default));
    public string? Later(object delay, string handler) => Later(delay, handler, "");
    public string? Later(object delay, string handler, object? data, string? queue = null) => Sync(() => EnqueueAsync(handler, data, queue, delay, default));
    public string? PushCommand(object command, string? queue = null) => Sync(() => PushCommandAsync(command, queue));
    public Task<string?> PushCommandAsync(object command, string? queue = null, CancellationToken cancellationToken = default) => EnqueueAsync(Queueable.AsCommand(command), "", queue, null, cancellationToken);
    public string? LaterCommand(object delay, object command, string? queue = null) => Sync(() => LaterCommandAsync(delay, command, queue));
    public Task<string?> LaterCommandAsync(object delay, object command, string? queue = null, CancellationToken cancellationToken = default) => EnqueueAsync(Queueable.AsCommand(command), "", queue, delay, cancellationToken);
    object? IQueue.Push(object command, string? queue) => PushCommand(command, queue);
    object? IQueue.Later(object delay, object command, string? queue) => LaterCommand(delay, command, queue);
    void IQueue.Bulk(IReadOnlyList<object> commands, string? queue) => BulkCommands(commands, queue);
    private bool ShouldDefer(object command) => transactions is not null && (command is IShouldQueueAfterCommit ? Read(command, "AfterCommit") is not false : Read(command, "AfterCommit") is { } value ? Arr.Truthy(value) : dispatchAfterCommit);
    private void RegisterRollback(object command)
    {
        if (transactions is null) return;
        var unique = QueueUniqueness.IsUnique(command) && (command is not Queueable options || options.UniqueLockOwner != "");
        var debounceOwner = (command as Queueable)?.DebounceOwner;
        if (!unique && !Arr.Truthy(debounceOwner)) return;
        var provider = services ?? throw new InvalidOperationException("Deferred lease cleanup requires queue services.");
        var uniqueLock = unique ? provider.GetRequiredService<IUniqueJobLock>() : null;
        var debounce = Arr.Truthy(debounceOwner) ? provider.GetRequiredService<LaravelDotnet.Bus.DebounceLock>() : null;
        transactions.AddCallbackForRollback(() => { uniqueLock?.Release(command); debounce?.Release(command, debounceOwner!); });
    }
    private async Task<string?> EnqueueAsync(object command, object? data, string? queue, object? delay, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command); cancellationToken.ThrowIfCancellationRequested(); var payload = CreatePayload(command, data, queue, delay);
        async Task<string?> Send()
        {
            events?.DispatchEvent(new Events.JobQueueing(ConnectionName, queue, command, payload, delay is null ? null : SecondsUntil(delay)));
            var id = await PushRawAsync(payload, queue, GetQueueableOptions(command, queue, payload, delay), cancellationToken).ConfigureAwait(false);
            events?.DispatchEvent(new Events.JobQueued(ConnectionName, queue, id, command, payload, delay is null ? null : SecondsUntil(delay))); return id;
        }
        if (!ShouldDefer(command)) return await Send().ConfigureAwait(false);
        RegisterRollback(command); return (string?)transactions!.AddCallback(() => Sync(Send));
    }
    private sealed record PreparedMessage(object Command, object? Delay, string Payload);
    public void Bulk(IReadOnlyList<string> handlers) => Bulk(handlers, "");
    public void Bulk(IReadOnlyList<string> handlers, object? data, string? queue = null) => Sync(async () => { await BulkPreparedAsync(handlers.Cast<object>().ToArray(), data, queue, default).ConfigureAwait(false); return true; });
    public void BulkCommands(IReadOnlyList<object> commands, string? queue = null) => Sync(async () => { await BulkCommandsAsync(commands, queue).ConfigureAwait(false); return true; });
    public Task BulkCommandsAsync(IReadOnlyList<object> commands, string? queue = null, CancellationToken cancellationToken = default) => BulkPreparedAsync(commands, "", queue, cancellationToken);
    private async Task BulkPreparedAsync(IReadOnlyList<object> commands, object? data, string? queue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(commands); cancellationToken.ThrowIfCancellationRequested(); if (commands.Count == 0) return;
        var immediate = new List<object>(); var deferred = new List<object>();
        foreach (var value in commands) { var command = Queueable.AsCommand(value); (ShouldDefer(command) ? deferred : immediate).Add(command); }
        PreparedMessage[] Prepare(IEnumerable<object> values) => values.Select(command => { var delay = command is string ? null : QueueConfiguration.Delay(command); return new PreparedMessage(command, delay, CreatePayload(command, data, queue, delay)); }).ToArray();
        if (immediate.Count > 0) await SendBatchAsync(Prepare(immediate), queue, cancellationToken).ConfigureAwait(false);
        if (deferred.Count > 0)
        {
            foreach (var command in deferred) RegisterRollback(command);
            var messages = Prepare(deferred);
            transactions!.AddCallback(() => Sync(async () => { await SendBatchAsync(messages, queue, cancellationToken).ConfigureAwait(false); return true; }));
        }
    }
    private async Task SendBatchAsync(PreparedMessage[] messages, string? queue, CancellationToken cancellationToken)
    {
        var entries = new List<SendMessageBatchRequestEntry>();
        for (var index = 0; index < messages.Length; index++)
        {
            var message = messages[index]; events?.DispatchEvent(new Events.JobQueueing(ConnectionName, queue, message.Command, message.Payload, message.Delay is null ? null : SecondsUntil(message.Delay)));
            var options = GetQueueableOptions(message.Command, queue, message.Payload, message.Delay);
            var entry = new SendMessageBatchRequestEntry { Id = index.ToString(CultureInfo.InvariantCulture), MessageBody = Offload(message.Payload), MessageGroupId = options.GetValueOrDefault("MessageGroupId") as string, MessageDeduplicationId = options.GetValueOrDefault("MessageDeduplicationId") as string };
            if (options.GetValueOrDefault("DelaySeconds") is { } delay) entry.DelaySeconds = Convert.ToInt32(delay, CultureInfo.InvariantCulture);
            entries.Add(entry);
        }
        var name = GetQueue(queue); var chunk = new List<SendMessageBatchRequestEntry>(); var bytes = 0;
        async Task SendChunk()
        {
            var response = await sqs.SendMessageBatchAsync(new SendMessageBatchRequest { QueueUrl = name, Entries = [.. chunk] }, cancellationToken).ConfigureAwait(false);
            foreach (var success in response.Successful ?? [])
            {
                if (!int.TryParse(success.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id < 0 || id >= messages.Length) continue;
                var message = messages[id]; events?.DispatchEvent(new Events.JobQueued(ConnectionName, queue, success.MessageId, message.Command, message.Payload, message.Delay is null ? null : SecondsUntil(message.Delay)));
            }
            if (response.Failed is { Count: > 0 } failed)
            {
                var first = failed[0]; throw new AmazonSQSException($"SQS SendMessageBatch rejected [{failed.Count}] of [{chunk.Count}] messages. First failure [{first.Code ?? "Unknown"}]: {first.Message ?? ""}") { ErrorCode = first.Code };
            }
        }
        foreach (var entry in entries)
        {
            var length = Encoding.UTF8.GetByteCount(entry.MessageBody);
            if (chunk.Count > 0 && (chunk.Count >= MaxMessagesPerBatch || (long)bytes + length > MaxPayloadSize)) { await SendChunk().ConfigureAwait(false); chunk.Clear(); bytes = 0; }
            chunk.Add(entry); bytes = checked(bytes + length);
        }
        if (chunk.Count > 0) await SendChunk().ConfigureAwait(false);
    }
}
