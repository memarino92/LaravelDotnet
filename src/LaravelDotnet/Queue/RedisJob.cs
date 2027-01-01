using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed class RedisJob : QueueJob
{
    private readonly RedisQueue transport;
    private readonly string queue;
    private IServiceProvider? executionServices;
    internal RedisJob(RedisQueue transport, string rawBody, string reservedBody, string queue, string? connection, EventDispatcher? events)
        : base(new(), rawBody, connection, _ => { }, value => events?.DispatchEvent(value)) { this.transport = transport; this.queue = queue; ReservedBody = reservedBody; }
    public string ReservedBody { get; }
    public RedisQueue GetRedisQueue() => transport;
    public override string Id => Payload.GetValueOrDefault("id") is { } id ? DataString.Read(id, false) ?? "" : "";
    public override string Queue => queue;
    public override int Attempts => Convert.ToInt32(Payload.GetValueOrDefault("attempts"), CultureInfo.InvariantCulture) + 1;
    public override Dictionary<string, object?> Payload
    {
        get { using var json = JsonDocument.Parse(RawBody); return json.RootElement.ValueKind == JsonValueKind.Object ? json.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => Read(property.Value), StringComparer.Ordinal) : new(); }
    }
    private static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetInt64(out var number) ? (object)number : value.GetDouble(), JsonValueKind.Array => value.EnumerateArray().Select(Read).ToArray(),
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(field => field.Name, field => Read(field.Value), StringComparer.Ordinal), _ => null
    };
    public override void Delete() { base.Delete(); transport.DeleteReserved(queue, this); }
    public override void Release(object? delay) { base.Release(delay); transport.DeleteAndRelease(queue, this, delay); }
    private bool IsObjectCommand => Payload.GetValueOrDefault("job") is "LaravelDotnet.Queue.Command" or "LaravelDotnet.Queue.CallQueuedHandler@CallAsync";
    internal override void PrepareForExecution(IServiceProvider services) => executionServices = services;
    public override ValueTask FireAsync(IServiceProvider services)
    {
        executionServices = services;
        return IsObjectCommand ? new CallQueuedHandler(services).CallAsync(this, transport.RestoreCommand(this, services)) : services.GetRequiredService<QueueHandlerRegistry>().FireAsync(this, services);
    }
    protected override void OnFailed(Exception? error)
    {
        if (executionServices is not { } provider) return;
        RedisQueue.Sync(async () => { await (IsObjectCommand ? new CallQueuedHandler(provider).FailedAsync(transport.RestoreCommand(this, provider), error, this) : provider.GetRequiredService<QueueHandlerRegistry>().FailedAsync(this, error, provider)).ConfigureAwait(false); return true; });
    }
}
