using System.Globalization;
using System.Text;
using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed class SqsOverflowOptions
{
    public bool Enabled { get; set; }
    public string? Store { get; set; }
    public bool Always { get; set; }
    public bool DeleteAfterProcessing { get; set; }
    public bool FlushOnClear { get; set; }
}

/// <summary>An SQS transport using an application-owned AWS client and explicitly registered durable command schemas.</summary>
public sealed partial class SqsQueue(IAmazonSQS client, string defaultQueue, string prefix = "", string suffix = "", bool dispatchAfterCommit = false,
    IServiceProvider? services = null, IQueueCommandCodec? codec = null, TimeProvider? clock = null, EventDispatcher? events = null,
    IQueueTransactions? transactions = null, QueueRoutes? routes = null, SqsOverflowOptions? overflow = null) : IQueue, IRawQueue, IQueueConnection, IQueueConsumer, IQueueInspection, IQueueCommandCodecProvider, IClearableQueue
{
    public const int MaxPayloadSize = 1048576;
    public const int MaxMessagesPerBatch = 10;
    public const string ExtendedPayloadCachePrefix = "laravel:sqs-payloads:";
    private readonly IAmazonSQS sqs = client ?? throw new ArgumentNullException(nameof(client));
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly SqsOverflowOptions overflowOptions = overflow ?? new();
    public string? ConnectionName { get; set; }
    public IAmazonSQS GetSqs() => sqs;
    public IQueueCommandCodec CommandCodec => codec ?? throw new InvalidOperationException("Object SQS submission requires a registered durable command codec.");
    public Func<string> UuidFactory { get; set; } = () => Guid.NewGuid().ToString();
    public Func<string>? DeduplicationIdFactory { get; set; }
    private string ResolveQueue(string name) => (routes ?? services?.GetService<QueueRoutes>())?.ForwardedQueue(name, ConnectionName) ?? name;
    public string GetQueue(string? queue = null)
    {
        var name = ResolveQueue(Arr.Truthy(queue) ? queue! : defaultQueue);
        if (Uri.TryCreate(name, UriKind.Absolute, out var url) && (url.IsFile || !string.IsNullOrEmpty(url.Host))) return name;
        var fifo = name.EndsWith(".fifo", StringComparison.Ordinal); if (fifo) name = name[..^5];
        if (!name.EndsWith(suffix, StringComparison.Ordinal)) name += suffix;
        return prefix.TrimEnd('/') + "/" + name + (fifo ? ".fifo" : "");
    }
    private async Task<long> AttributeCountAsync(string? queue, string[] attributes, CancellationToken cancellationToken)
    {
        var response = await sqs.GetQueueAttributesAsync(new GetQueueAttributesRequest { QueueUrl = GetQueue(queue), AttributeNames = [.. attributes] }, cancellationToken).ConfigureAwait(false);
        return attributes.Sum(name => long.TryParse(response.Attributes?.GetValueOrDefault(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : 0);
    }
    public Task<long> SizeAsync(string? queue = null, CancellationToken cancellationToken = default) => AttributeCountAsync(queue, ["ApproximateNumberOfMessages", "ApproximateNumberOfMessagesDelayed", "ApproximateNumberOfMessagesNotVisible"], cancellationToken);
    public Task<long> PendingSizeAsync(string? queue = null, CancellationToken cancellationToken = default) => AttributeCountAsync(queue, ["ApproximateNumberOfMessages"], cancellationToken);
    public Task<long> DelayedSizeAsync(string? queue = null, CancellationToken cancellationToken = default) => AttributeCountAsync(queue, ["ApproximateNumberOfMessagesDelayed"], cancellationToken);
    public Task<long> ReservedSizeAsync(string? queue = null, CancellationToken cancellationToken = default) => AttributeCountAsync(queue, ["ApproximateNumberOfMessagesNotVisible"], cancellationToken);
    public long Size(string? queue = null) => Sync(() => SizeAsync(queue));
    public long PendingSize(string? queue = null) => Sync(() => PendingSizeAsync(queue));
    public long DelayedSize(string? queue = null) => Sync(() => DelayedSizeAsync(queue));
    public long ReservedSize(string? queue = null) => Sync(() => ReservedSizeAsync(queue));
    public long TotalSize() => 0;
    public long TotalPendingSize() => 0;
    public long TotalDelayedSize() => 0;
    public long TotalReservedSize() => 0;
    public long? CreationTimeOfOldestPendingJob(string? queue = null) => null;
    public IReadOnlyList<InspectedJob> PendingJobs(string? queue = null) => [];
    public IReadOnlyList<InspectedJob> DelayedJobs(string? queue = null) => [];
    public IReadOnlyList<InspectedJob> ReservedJobs(string? queue = null) => [];
    public IReadOnlyList<InspectedJob> AllPendingJobs() => [];
    public IReadOnlyList<InspectedJob> AllDelayedJobs() => [];
    public IReadOnlyList<InspectedJob> AllReservedJobs() => [];
    public async Task<string?> PushRawAsync(string payload, string? queue = null, IReadOnlyDictionary<string, object?>? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payload); cancellationToken.ThrowIfCancellationRequested();
        var request = new SendMessageRequest { QueueUrl = GetQueue(queue), MessageBody = Offload(payload) };
        if (options?.GetValueOrDefault("DelaySeconds") is { } delay) request.DelaySeconds = Convert.ToInt32(delay, CultureInfo.InvariantCulture);
        request.MessageGroupId = options?.GetValueOrDefault("MessageGroupId") as string;
        request.MessageDeduplicationId = options?.GetValueOrDefault("MessageDeduplicationId") as string;
        return (await sqs.SendMessageAsync(request, cancellationToken).ConfigureAwait(false)).MessageId;
    }
    public string? PushRaw(string payload, string? queue = null, IReadOnlyDictionary<string, object?>? options = null) => Sync(() => PushRawAsync(payload, queue, options));
    object? IRawQueue.PushRaw(string payload, string? queue, IReadOnlyDictionary<string, object?>? options) => PushRaw(payload, queue, options);
    public async Task<SqsJob?> PopAsync(string? queue = null, CancellationToken cancellationToken = default)
    {
        var name = GetQueue(queue);
        var response = await sqs.ReceiveMessageAsync(new ReceiveMessageRequest { QueueUrl = name, MessageSystemAttributeNames = [MessageSystemAttributeName.ApproximateReceiveCount] }, cancellationToken).ConfigureAwait(false);
        return response.Messages is { Count: > 0 } messages ? new SqsJob(this, messages[0], name, ConnectionName, events, overflowOptions) : null;
    }
    public SqsJob? Pop(string? queue = null) => Sync(() => PopAsync(queue));
    QueueJob? IQueueConsumer.Pop(string? queue) => Pop(queue);
    public async Task<long> ClearAsync(string? queue = null, CancellationToken cancellationToken = default)
    {
        var size = await SizeAsync(queue, cancellationToken).ConfigureAwait(false);
        await sqs.PurgeQueueAsync(new PurgeQueueRequest { QueueUrl = GetQueue(queue) }, cancellationToken).ConfigureAwait(false);
        if (overflowOptions.Enabled && overflowOptions.FlushOnClear) OverflowStore().Store.Flush();
        return size;
    }
    public long Clear(string? queue = null) => Sync(() => ClearAsync(queue));
    internal CacheRepository OverflowStore() => (services ?? throw new InvalidOperationException("SQS overflow requires cache services.")).GetRequiredService<CacheStoreRegistry>().Store(overflowOptions.Store);
    private string Offload(string payload)
    {
        if (!overflowOptions.Enabled || !overflowOptions.Always && Encoding.UTF8.GetByteCount(payload) < MaxPayloadSize) return payload;
        string? uuid = null;
        try { using var json = JsonDocument.Parse(payload); if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("uuid", out var id) && id.ValueKind != JsonValueKind.Null) uuid = DataString.Read(id.ValueKind == JsonValueKind.String ? id.GetString() : id.ToString(), false); }
        catch (JsonException) { }
        var pointer = ExtendedPayloadCachePrefix + (uuid ?? UuidFactory()); OverflowStore().Put(pointer, payload);
        return JsonSerializer.Serialize(new Dictionary<string, object?> { ["@pointer"] = pointer });
    }
    internal static T Sync<T>(Func<Task<T>> callback)
    {
        var context = SynchronizationContext.Current;
        try { SynchronizationContext.SetSynchronizationContext(null); return callback().GetAwaiter().GetResult(); }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
    }
}
