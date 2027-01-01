using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed partial class SqsQueue
{
    public object? GetJobExpiration(object command) => QueueConfiguration.Expiration(command, time);
    private static object? Read(object value, string name) => value.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(value)
        ?? value.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(value);
    private static object? Invoke(object value, MethodInfo method, params object?[] arguments) => LaravelDotnet.Events.QueuedListenerInvocation.Invoke(value, method, arguments);
    private static object? InvokeCallback(Delegate callback, params object?[] arguments)
    {
        try { return callback.DynamicInvoke(arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
    private long SecondsUntil(object value) => value switch
    {
        DateTimeOffset instant => Math.Max(0, instant.ToUnixTimeSeconds() - time.GetUtcNow().ToUnixTimeSeconds()),
        DateTime instant => Math.Max(0, new DateTimeOffset(instant).ToUnixTimeSeconds() - time.GetUtcNow().ToUnixTimeSeconds()),
        TimeSpan interval => Math.Max(0, (long)interval.TotalSeconds),
        _ => decimal.ToInt64(Convert.ToDecimal(value, CultureInfo.InvariantCulture)),
    };
    private string CreatePayload(object command, object? data, string? queue, object? delay)
    {
        var name = Arr.Truthy(queue) ? queue! : defaultQueue;
        var payload = new Dictionary<string, object?> { ["uuid"] = UuidFactory(), ["displayName"] = command is string handler ? handler.Split('@')[0] : command.GetType().GetMethod("DisplayName", Type.EmptyTypes) is { } display ? Invoke(command, display) : command.GetType().FullName,
            ["job"] = command is string text ? text : "LaravelDotnet.Queue.CallQueuedHandler@CallAsync", ["maxTries"] = command is string ? null : QueueConfiguration.Tries(command),
            ["maxExceptions"] = command is string ? null : QueueConfiguration.MaxExceptions(command), ["failOnTimeout"] = command is not string && Arr.Truthy(QueueConfiguration.FailOnTimeout(command)),
            ["backoff"] = command is string ? null : FormatBackoff(QueueConfiguration.Backoff(command)), ["timeout"] = command is string ? null : QueueConfiguration.Timeout(command),
            ["data"] = command is string ? data : new Dictionary<string, object?> { ["commandName"] = command.GetType().FullName, ["command"] = command, ["batchId"] = Read(command, "BatchId") },
            ["createdAt"] = time.GetUtcNow().ToUnixTimeSeconds() };
        if (command is not string)
        {
            payload["retryUntil"] = GetJobExpiration(command); payload["countCrashesAsExceptions"] = QueueConfiguration.CountCrashesAsExceptions(command) ?? false;
            payload["deleteWhenMissingModels"] = QueueConfiguration.DeleteWhenMissingModels(command) ?? false;
        }
        if (services?.GetService<QueueDispatchContext>() is { } context) payload["hiddenContext"] = context.CaptureHidden();
        QueuePayloadHooks.Apply(ConnectionName, name, payload);
        if (command is not string)
        {
            var snapshot = QueueJson.Capture(CommandCodec, command, payload, name);
            if (payload["data"] is not IReadOnlyDictionary<string, object?> hookedData) throw new ArgumentException("Object queue payload data must be a dictionary.");
            var encoded = new Dictionary<string, object?>(hookedData) { ["commandName"] = command.GetType().FullName, ["command"] = snapshot.Body }; encoded.Remove("commandEncrypted");
            if (QueueCommandEncryption.ShouldEncrypt(command) && services?.GetService<LaravelDotnet.Encryption.IEncrypter>() is { } encrypter) { encoded["command"] = encrypter.Encrypt(snapshot.Body); encoded["commandEncrypted"] = true; }
            payload["data"] = encoded;
        }
        payload["delay"] = delay is null ? null : SecondsUntil(delay);
        return QueueJson.Serialize(payload, name);
    }
    private string? FormatBackoff(object? value) => value is null ? null : string.Join(",", (value is IEnumerable values && value is not string ? values.Cast<object?>() : [value])
        .Select(item => item is DateTime or DateTimeOffset ? SecondsUntil(item).ToString(CultureInfo.InvariantCulture) : DataString.Read(item, false)));
    public IReadOnlyDictionary<string, object?> GetQueueableOptions(object command, string? queue, string payload, object? delay = null)
    {
        var name = ResolveQueue(queue ?? defaultQueue); var fifo = name.EndsWith(".fifo", StringComparison.Ordinal); var options = new Dictionary<string, object?>();
        if (Arr.Truthy(delay) && !fifo) options["DelaySeconds"] = SecondsUntil(delay!);
        if (command is string && !fifo) return options;
        string? group = null;
        if (command is not string)
        {
            var value = Read(command, "MessageGroup");
            if (value is null && command.GetType().GetMethod("MessageGroup", Type.EmptyTypes) is { } method) value = Invoke(command, method);
            group = value is null || value is string text && text.Trim(' ', '\t', '\r', '\n', '\v', '\0').Length == 0 ? null : DataString.Read(value, false);
        }
        group ??= fifo ? name : null;
        if (Arr.Truthy(group)) options["MessageGroupId"] = group;
        if (fifo)
        {
            object? deduplication;
            if (command is not string && Read(command, "Deduplicator") is Delegate callback)
                deduplication = callback.Target is NamedQueueDeduplicator named
                    ? (services ?? throw new InvalidOperationException("A named deduplicator requires its service scope.")).GetRequiredService<IQueueDeduplicatorRegistry>().Invoke(named.Name, services, named.State, payload, name)
                    : InvokeCallback(callback, payload, name);
            else if (command is not string && command.GetType().GetMethod("DeduplicationId", [typeof(string), typeof(string)]) is { } method) deduplication = Invoke(command, method, payload, name);
            else deduplication = DeduplicationIdFactory?.Invoke() ?? Guid.CreateVersion7(time.GetUtcNow()).ToString();
            var id = deduplication is null ? null : DataString.Read(deduplication, false);
            if (Arr.Truthy(id)) options["MessageDeduplicationId"] = id;
        }
        return options.Where(pair => Arr.Truthy(pair.Value)).ToDictionary(pair => pair.Key, pair => pair.Value);
    }
    internal IQueueCommandSnapshot RestoreCommand(SqsJob job, IServiceProvider executionServices)
    {
        using var json = JsonDocument.Parse(job.RawBody); var data = json.RootElement.GetProperty("data"); var body = data.GetProperty("command").GetString()!;
        if (data.TryGetProperty("commandEncrypted", out var encrypted) && encrypted.ValueKind == JsonValueKind.True) body = QueueCommandEncryption.Decrypt(body, executionServices.GetService<LaravelDotnet.Encryption.IEncrypter>() ?? services?.GetService<LaravelDotnet.Encryption.IEncrypter>());
        return CommandCodec.Decode(body);
    }
}
