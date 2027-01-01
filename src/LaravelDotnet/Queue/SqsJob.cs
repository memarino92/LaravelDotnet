using System.Globalization;
using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using LaravelDotnet.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed class SqsJob : QueueJob
{
    private readonly SqsQueue transport;
    private readonly Message message;
    private readonly string queue;
    private readonly SqsOverflowOptions overflow;
    private string? rawBody;
    private IServiceProvider? executionServices;
    internal SqsJob(SqsQueue transport, Message message, string queue, string? connection, EventDispatcher? events, SqsOverflowOptions overflow)
        : base(new(), message.Body ?? "", connection, _ => { }, failure => events?.DispatchEvent(failure))
    { this.transport = transport; this.message = message; this.queue = queue; this.overflow = overflow; }
    public override string Id => message.MessageId ?? "";
    public override string Queue => queue;
    public override int Attempts => int.TryParse(message.Attributes?.GetValueOrDefault("ApproximateReceiveCount"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var attempts) ? attempts : 0;
    public IAmazonSQS GetSqs() => transport.GetSqs();
    public Message GetSqsJob() => message;
    public override string RawBody
    {
        get
        {
            if (rawBody is not null) return rawBody;
            if (OverflowPointer() is { } pointer) return rawBody = transport.OverflowStore().Get(pointer) as string ?? throw new InvalidOperationException("The SQS overflow payload is missing: " + pointer);
            return message.Body ?? "";
        }
    }
    private string? OverflowPointer()
    {
        if (!overflow.Enabled || string.IsNullOrEmpty(message.Body)) return null;
        try { using var document = JsonDocument.Parse(message.Body); var pointer = document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("@pointer", out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null; return Arr.Truthy(pointer) ? pointer : null; }
        catch (JsonException) { return null; }
    }
    public override object? Backoff => Payload.GetValueOrDefault("backoff");
    public override Dictionary<string, object?> Payload
    {
        get { using var document = JsonDocument.Parse(RawBody); return document.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => Read(property.Value), StringComparer.Ordinal); }
    }
    private static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetInt64(out var integer) ? (object)integer : value.GetDouble(),
        JsonValueKind.Array => value.EnumerateArray().Select(Read).ToArray(), JsonValueKind.Object => value.EnumerateObject().ToDictionary(property => property.Name, property => Read(property.Value), StringComparer.Ordinal), _ => null,
    };
    public async Task ReleaseAsync(int delay = 0, CancellationToken cancellationToken = default)
    {
        base.Release(delay);
        await GetSqs().ChangeMessageVisibilityAsync(new ChangeMessageVisibilityRequest { QueueUrl = queue, ReceiptHandle = message.ReceiptHandle, VisibilityTimeout = delay }, cancellationToken).ConfigureAwait(false);
    }
    public override void Release(object? delay) => SqsQueue.Sync(async () => { await ReleaseAsync(delay is null ? 0 : Convert.ToInt32(delay, CultureInfo.InvariantCulture)).ConfigureAwait(false); return true; });
    public async Task DeleteAsync(CancellationToken cancellationToken = default)
    {
        base.Delete();
        await GetSqs().DeleteMessageAsync(new DeleteMessageRequest { QueueUrl = queue, ReceiptHandle = message.ReceiptHandle }, cancellationToken).ConfigureAwait(false);
        if (overflow.DeleteAfterProcessing && OverflowPointer() is { } pointer) transport.OverflowStore().Forget(pointer);
    }
    public override void Delete() => SqsQueue.Sync(async () => { await DeleteAsync().ConfigureAwait(false); return true; });
    internal override void PrepareForExecution(IServiceProvider services) => executionServices = services;
    private bool IsObjectCommand => Payload.GetValueOrDefault("job") is "LaravelDotnet.Queue.Command" or "LaravelDotnet.Queue.CallQueuedHandler@CallAsync";
    public override ValueTask FireAsync(IServiceProvider services)
    {
        executionServices = services;
        return IsObjectCommand ? new CallQueuedHandler(services).CallAsync(this, transport.RestoreCommand(this, services)) : services.GetRequiredService<QueueHandlerRegistry>().FireAsync(this, services);
    }
    protected override void OnFailed(Exception? error)
    {
        if (executionServices is not { } provider) return;
        SqsQueue.Sync(async () => { await (IsObjectCommand ? new CallQueuedHandler(provider).FailedAsync(transport.RestoreCommand(this, provider), error, this) : provider.GetRequiredService<QueueHandlerRegistry>().FailedAsync(this, error, provider)).ConfigureAwait(false); return true; });
    }
}
