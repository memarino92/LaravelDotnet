using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using LaravelDotnet.Encryption;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed partial class RedisQueue
{
    public object? GetJobExpiration(object command) => QueueConfiguration.Expiration(command, time);
    private static object? Read(object value, string name) => value.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(value)
        ?? value.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(value);
    private string CreatePayload(object command, object? data, string? queue, object? delay = null)
    {
        var payload = new Dictionary<string, object?>
        {
            ["uuid"] = UuidFactory(), ["displayName"] = command is string handler ? handler.Split('@')[0] : command.GetType().GetMethod("DisplayName", Type.EmptyTypes) is { } display ? LaravelDotnet.Events.QueuedListenerInvocation.Invoke(command, display, []) : command.GetType().FullName,
            ["job"] = command is string name ? name : "LaravelDotnet.Queue.CallQueuedHandler@CallAsync", ["maxTries"] = command is string ? null : QueueConfiguration.Tries(command),
            ["maxExceptions"] = command is string ? null : QueueConfiguration.MaxExceptions(command), ["failOnTimeout"] = command is not string && Arr.Truthy(QueueConfiguration.FailOnTimeout(command)),
            ["backoff"] = command is string ? null : Backoff(QueueConfiguration.Backoff(command)), ["timeout"] = command is string ? null : QueueConfiguration.Timeout(command),
            ["data"] = command is string ? data : new Dictionary<string, object?> { ["commandName"] = command.GetType().FullName, ["command"] = command, ["batchId"] = Read(command, "BatchId") },
            ["createdAt"] = time.GetUtcNow().ToUnixTimeSeconds()
        };
        if (command is not string)
        {
            payload["retryUntil"] = GetJobExpiration(command); payload["countCrashesAsExceptions"] = QueueConfiguration.CountCrashesAsExceptions(command) ?? false;
            payload["deleteWhenMissingModels"] = QueueConfiguration.DeleteWhenMissingModels(command) ?? false;
        }
        if (services?.GetService<QueueDispatchContext>() is { } context) payload["hiddenContext"] = context.CaptureHidden();
        QueuePayloadHooks.Apply(ConnectionName, GetQueue(queue), payload);
        if (command is not string)
        {
            var snapshot = QueueJson.Capture(CommandCodec, command, payload, GetQueue(queue));
            if (payload["data"] is not IReadOnlyDictionary<string, object?> hookedData) throw new ArgumentException("Object queue payload data must be a dictionary.");
            var encoded = new Dictionary<string, object?>(hookedData) { ["commandName"] = command.GetType().FullName, ["command"] = snapshot.Body }; encoded.Remove("commandEncrypted");
            if (QueueCommandEncryption.ShouldEncrypt(command) && services?.GetService<IEncrypter>() is { } encrypter) { encoded["command"] = encrypter.Encrypt(snapshot.Body); encoded["commandEncrypted"] = true; }
            payload["data"] = encoded;
        }
        payload["id"] = IdFactory(); payload["attempts"] = 0;
        payload["delay"] = delay is null ? null : SecondsUntil(delay);
        return QueueJson.Serialize(payload, GetQueue(queue));
    }
    private string? Backoff(object? value) => value is null ? null : string.Join(",", (value is IEnumerable values && value is not string ? values.Cast<object?>() : [value])
        .Select(item => item is DateTime or DateTimeOffset ? SecondsUntil(item).ToString(CultureInfo.InvariantCulture) : DataString.Read(item, false)));
    public IQueueCommandSnapshot RestoreCommand(RedisJob job, IServiceProvider? executionServices = null)
    {
        using var json = JsonDocument.Parse(job.RawBody); var data = json.RootElement.GetProperty("data"); var body = data.GetProperty("command").GetString()!;
        if (data.TryGetProperty("commandEncrypted", out var encrypted) && encrypted.ValueKind == JsonValueKind.True) body = QueueCommandEncryption.Decrypt(body, (executionServices ?? services)?.GetService<IEncrypter>());
        return CommandCodec.Decode(body);
    }
    public object? RestoreCommandForRetry(string payload, IServiceProvider? executionServices = null) => QueueRetryPayload.Restore(payload, CommandCodec, (executionServices ?? services)?.GetService<IEncrypter>(), executionServices ?? services);
}
