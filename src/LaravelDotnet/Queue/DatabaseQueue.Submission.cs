using System.Globalization;
using System.Text.Json;

namespace LaravelDotnet.Queue;

public partial class DatabaseQueue
{
    public Func<string> UuidFactory { get; set; } = () => Guid.NewGuid().ToString();
    public static void CreatePayloadUsing(QueuePayloadHook? callback) => QueuePayloadHooks.Register(callback);
    public long? Push(string handler) => Enqueue(handler, "", null, null);
    public long? Push(string handler, object? data, string? queue = null) => Enqueue(handler, data, queue, null);
    public long? Later(object delay, string handler) => Enqueue(handler, "", null, delay);
    public long? Later(object delay, string handler, object? data, string? queue = null) => Enqueue(handler, data, queue, delay);
    public bool? Bulk(IReadOnlyList<string> handlers) => Bulk(handlers, "");
    public bool? Bulk(IReadOnlyList<string> handlers, object? data, string? queue = null)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        return BulkPrepared(handlers.Cast<object>().ToArray(), data, queue);
    }
    private long? Enqueue(string handler, object? data, string? requestedQueue, object? delay)
    {
        var name = GetQueue(requestedQueue); var raw = CreateHandlerPayload(handler, data, name, delay);
        return EnqueuePrepared(handler, requestedQueue, name, raw, delay);
    }
    private string CreateHandlerPayload(string handler, object? data, string queue, object? delay)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var payload = new Dictionary<string, object?> {
            ["uuid"] = UuidFactory(), ["displayName"] = handler.Split('@')[0], ["job"] = handler,
            ["maxTries"] = null, ["maxExceptions"] = null, ["failOnTimeout"] = false, ["backoff"] = null, ["timeout"] = null,
            ["data"] = data, ["createdAt"] = time.GetUtcNow().ToUnixTimeSeconds() };
        QueuePayloadHooks.Apply(ConnectionName, queue, payload);
        payload["delay"] = delay is null ? null : SecondsUntil(delay);
        return JsonSerializer.Serialize(payload);
    }
    private double StorageDelay(object? delay) => delay switch {
        null => 0, DateTimeOffset instant => (instant - time.GetUtcNow()).TotalSeconds,
        DateTime instant => (new DateTimeOffset(instant) - time.GetUtcNow()).TotalSeconds,
        TimeSpan interval => interval.TotalSeconds, _ => Convert.ToDouble(delay, CultureInfo.InvariantCulture) };
    private long? AbsoluteAvailability(object? delay) => delay switch { DateTimeOffset instant => instant.ToUnixTimeSeconds(), DateTime instant => new DateTimeOffset(instant).ToUnixTimeSeconds(), TimeSpan interval => time.GetUtcNow().Add(interval).ToUnixTimeSeconds(), _ => null };
    private long SecondsUntil(object delay) => AbsoluteAvailability(delay) is { } at ? Math.Max(0, at - time.GetUtcNow().ToUnixTimeSeconds()) : (long)StorageDelay(delay);
}
