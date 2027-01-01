using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public partial class DatabaseQueue
{
    public long? PushCommand(object command, string? queue = null) => command is string handler ? Push(handler, "", queue) : EnqueueCommand(Queueable.AsCommand(command), queue, null);
    public long? LaterCommand(object delay, object command, string? queue = null) => command is string handler ? Later(delay, handler, "", queue) : EnqueueCommand(Queueable.AsCommand(command), queue, delay);
    object? IQueue.Push(object command, string? queue) => PushCommand(command, queue);
    object? IQueue.Later(object delay, object command, string? queue) => LaterCommand(delay, command, queue);
    void IQueue.Bulk(IReadOnlyList<object> commands, string? queue) => BulkCommands(commands, queue);
    public bool? BulkCommands(IReadOnlyList<object> commands, string? queue = null) => BulkPrepared(commands, "", queue);
    private bool? BulkPrepared(IReadOnlyList<object> commands, object? data, string? queue)
    {
        ArgumentNullException.ThrowIfNull(commands); var name = GetQueue(queue);
        var immediate = new List<object>(); var deferred = new List<object>(); var canDefer = CanDefer;
        foreach (var value in commands) { var command = Queueable.AsCommand(value); if (canDefer && ShouldDefer(command)) deferred.Add(command); else immediate.Add(command); }
        (string Payload, object? Delay) Prepare(object command)
        {
            var delay = command is string ? null : QueueConfiguration.Delay(command);
            return (command is string handler ? CreateHandlerPayload(handler, data, GetQueue(name), null) : CreateCommandPayload(command, GetQueue(name), null), delay);
        }
        bool Insert((string Payload, object? Delay)[] jobs)
        {
            var now = time.GetUtcNow();
            var rows = jobs.Select(job => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["queue"] = name, ["payload"] = job.Payload, ["attempts"] = 0, ["reserved_at"] = null,
                ["available_at"] = AbsoluteAvailability(job.Delay) ?? now.AddSeconds(StorageDelay(job.Delay)).ToUnixTimeSeconds(), ["created_at"] = time.GetUtcNow().ToUnixTimeSeconds() }).ToArray();
            return GetTable().Insert(database, rows, ActiveTransaction);
        }
        bool? result = null;
        if (immediate.Count > 0 || deferred.Count == 0) result = Insert(immediate.Select(Prepare).ToArray());
        if (deferred.Count > 0)
        {
            foreach (var command in deferred)
                if (RollbackAction(command) is { } rollback) { if (ActiveTransaction is not null) LaravelDotnet.Database.DatabaseTransactions.TryOnRollback(database, rollback); else transactions?.AddCallbackForRollback(rollback); }
            var jobs = deferred.Select(Prepare).ToArray();
            var deferredByDatabase = ActiveTransaction is not null && LaravelDotnet.Database.DatabaseTransactions.TryDefer(database, () => Insert(jobs));
            if (!deferredByDatabase) { if (transactions is not null) transactions.AddCallback(() => Insert(jobs)); else Insert(jobs); }
        }
        return result;
    }
    public IQueueCommandSnapshot RestoreCommand(DatabaseJob job, IServiceProvider? executionServices = null)
    {
        using var json = JsonDocument.Parse(job.RawBody);
        if (json.RootElement.GetProperty("job").GetString() is not ("LaravelDotnet.Queue.Command" or "LaravelDotnet.Queue.CallQueuedHandler@CallAsync")) throw new InvalidOperationException("This payload does not contain an encoded CLR command.");
        var data = json.RootElement.GetProperty("data"); var body = data.GetProperty("command").GetString()!;
        if (data.TryGetProperty("commandEncrypted", out var encrypted) && encrypted.ValueKind == JsonValueKind.True)
            body = QueueCommandEncryption.Decrypt(body, executionServices?.GetService<LaravelDotnet.Encryption.IEncrypter>() ?? services?.GetService<LaravelDotnet.Encryption.IEncrypter>() ?? encrypter);
        return RequireCodec().Decode(body);
    }
    internal static bool IsObjectCommand(DatabaseJob job) => job.Payload.GetValueOrDefault("job") is "LaravelDotnet.Queue.Command" or "LaravelDotnet.Queue.CallQueuedHandler@CallAsync";
    private IQueueCommandCodec RequireCodec() => codec ?? throw new InvalidOperationException("Object database queue submission requires an IQueueCommandCodec with registered durable schemas.");
    private long? EnqueueCommand(object command, string? requestedQueue, object? delay)
    {
        var name = GetQueue(requestedQueue); var raw = CreateCommandPayload(command, name, delay);
        return EnqueuePrepared(command, requestedQueue, raw, delay);
    }
    private string CreateCommandPayload(object command, string name, object? delay)
    {
        ArgumentNullException.ThrowIfNull(command); var serializer = RequireCodec(); var type = command.GetType();
        object? Read(string property) => type.GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(command) ?? type.GetField(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(command);
        var data = new Dictionary<string, object?> { ["commandName"] = type.FullName, ["command"] = command, ["batchId"] = Read("BatchId") };
        var payload = new Dictionary<string, object?> {
            ["uuid"] = UuidFactory(), ["displayName"] = type.GetMethod("DisplayName", Type.EmptyTypes)?.Invoke(command, null) ?? type.FullName,
            ["job"] = "LaravelDotnet.Queue.CallQueuedHandler@CallAsync", ["maxTries"] = QueueConfiguration.Tries(command), ["maxExceptions"] = QueueConfiguration.MaxExceptions(command),
            ["failOnTimeout"] = QueueConfiguration.FailOnTimeout(command) ?? false, ["countCrashesAsExceptions"] = QueueConfiguration.CountCrashesAsExceptions(command) ?? false,
            ["backoff"] = FormatBackoff(QueueConfiguration.Backoff(command)), ["timeout"] = QueueConfiguration.Timeout(command), ["retryUntil"] = GetJobExpiration(command),
            ["deleteWhenMissingModels"] = QueueConfiguration.DeleteWhenMissingModels(command) ?? false,
            ["data"] = data, ["createdAt"] = time.GetUtcNow().ToUnixTimeSeconds() };
        if (services?.GetService<QueueDispatchContext>() is { } context) payload["hiddenContext"] = context.CaptureHidden();
        QueuePayloadHooks.Apply(ConnectionName, name, payload);
        var snapshot = serializer.Capture(command);
        if (payload["data"] is not IReadOnlyDictionary<string, object?> hookedData) throw new ArgumentException("Object queue payload data must be a dictionary.");
        var encoded = new Dictionary<string, object?>(hookedData) { ["commandName"] = type.FullName, ["command"] = snapshot.Body };
        // Keep arbitrary application codec bodies valid; the explicit flag avoids guessing their format.
        encoded.Remove("commandEncrypted");
        if (QueueCommandEncryption.ShouldEncrypt(command) && (services?.GetService<LaravelDotnet.Encryption.IEncrypter>() ?? encrypter) is { } encryption)
        {
            encoded["command"] = encryption.Encrypt(snapshot.Body); encoded["commandEncrypted"] = true;
        }
        payload["data"] = encoded; payload["delay"] = delay is null ? null : SecondsUntil(delay);
        return JsonSerializer.Serialize(payload);
    }
    private string? FormatBackoff(object? value) => value is null ? null : string.Join(",", (value is System.Collections.IEnumerable values && value is not string ? values.Cast<object?>() : [value])
        .Select(item => item is DateTime or DateTimeOffset ? SecondsUntil(item).ToString(System.Globalization.CultureInfo.InvariantCulture) : LaravelDotnet.Support.DataString.Read(item, false)));
}
