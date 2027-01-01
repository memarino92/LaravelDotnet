using System.Reflection;
using System.Text.Json;

namespace LaravelDotnet.Queue;

public partial class DatabaseQueue
{
    public long PushCommand(object command, string? queue = null) => command is string handler ? Push(handler, "", queue) : EnqueueCommand(command, queue, null);
    public long LaterCommand(object delay, object command, string? queue = null) => command is string handler ? Later(delay, handler, "", queue) : EnqueueCommand(command, queue, delay);
    object? IQueue.Push(object command, string? queue) => PushCommand(command, queue);
    object? IQueue.Later(object delay, object command, string? queue) => LaterCommand(delay, command, queue);
    void IQueue.Bulk(IReadOnlyList<object> commands, string? queue) => BulkCommands(commands, queue);
    public bool BulkCommands(IReadOnlyList<object> commands, string? queue = null)
    {
        var name = GetQueue(queue); var now = time.GetUtcNow();
        var rows = commands.Select(command => {
            var delay = command is string ? null : QueueConfiguration.Delay(command);
            var payload = command is string handler ? CreateHandlerPayload(handler, "", name, null) : CreateCommandPayload(command, name, null);
            return (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["queue"] = name, ["payload"] = payload, ["attempts"] = 0, ["reserved_at"] = null,
                ["available_at"] = AbsoluteAvailability(delay) ?? now.AddSeconds(StorageDelay(delay)).ToUnixTimeSeconds(), ["created_at"] = time.GetUtcNow().ToUnixTimeSeconds() };
        }).ToArray();
        return GetTable().Insert(database, rows);
    }
    public IQueueCommandSnapshot RestoreCommand(DatabaseJob job)
    {
        using var json = JsonDocument.Parse(job.RawBody);
        if (json.RootElement.GetProperty("job").GetString() != "LaravelDotnet.Queue.Command") throw new InvalidOperationException("This payload does not contain an encoded CLR command.");
        return RequireCodec().Decode(json.RootElement.GetProperty("data").GetProperty("command").GetString()!);
    }
    private IQueueCommandCodec RequireCodec() => codec ?? throw new InvalidOperationException("Object database queue submission requires an IQueueCommandCodec with registered durable schemas.");
    private long EnqueueCommand(object command, string? requestedQueue, object? delay)
    {
        var name = GetQueue(requestedQueue); var raw = CreateCommandPayload(command, name, delay);
        events?.DispatchEvent(new Events.JobQueueing(ConnectionName, requestedQueue, command, raw, delay is null ? null : SecondsUntil(delay)));
        var id = InsertPayload(name, raw, StorageDelay(delay), 0, null, AbsoluteAvailability(delay));
        events?.DispatchEvent(new Events.JobQueued(ConnectionName, requestedQueue, id, command, raw, delay is null ? null : SecondsUntil(delay)));
        return id;
    }
    private string CreateCommandPayload(object command, string name, object? delay)
    {
        ArgumentNullException.ThrowIfNull(command); var serializer = RequireCodec(); var type = command.GetType();
        object? Read(string property) => type.GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(command) ?? type.GetField(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(command);
        var data = new Dictionary<string, object?> { ["commandName"] = type.FullName, ["command"] = command, ["batchId"] = Read("BatchId") };
        var payload = new Dictionary<string, object?> {
            ["uuid"] = UuidFactory(), ["displayName"] = type.GetMethod("DisplayName", Type.EmptyTypes)?.Invoke(command, null) ?? type.FullName,
            ["job"] = "LaravelDotnet.Queue.Command", ["maxTries"] = QueueConfiguration.Tries(command), ["maxExceptions"] = QueueConfiguration.MaxExceptions(command),
            ["failOnTimeout"] = QueueConfiguration.FailOnTimeout(command) ?? false, ["countCrashesAsExceptions"] = QueueConfiguration.CountCrashesAsExceptions(command) ?? false,
            ["backoff"] = FormatBackoff(QueueConfiguration.Backoff(command)), ["timeout"] = QueueConfiguration.Timeout(command), ["retryUntil"] = Read("RetryUntil"),
            ["deleteWhenMissingModels"] = QueueConfiguration.DeleteWhenMissingModels(command) ?? false,
            ["data"] = data, ["createdAt"] = time.GetUtcNow().ToUnixTimeSeconds() };
        QueuePayloadHooks.Apply(ConnectionName, name, payload);
        var snapshot = serializer.Capture(command);
        if (payload["data"] is not IReadOnlyDictionary<string, object?> hookedData) throw new ArgumentException("Object queue payload data must be a dictionary.");
        var encoded = new Dictionary<string, object?>(hookedData) { ["commandName"] = type.FullName, ["command"] = snapshot.Body };
        payload["data"] = encoded; payload["delay"] = delay is null ? null : SecondsUntil(delay);
        return JsonSerializer.Serialize(payload);
    }
    private string? FormatBackoff(object? value) => value is null ? null : string.Join(",", (value is System.Collections.IEnumerable values && value is not string ? values.Cast<object?>() : [value])
        .Select(item => item is DateTime or DateTimeOffset ? SecondsUntil(item).ToString(System.Globalization.CultureInfo.InvariantCulture) : LaravelDotnet.Support.DataString.Read(item, false)));
}
