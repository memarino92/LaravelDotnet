using System.Text.Json;
using LaravelDotnet.Encryption;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public interface IQueueRetryCommandRestorer
{
    object? RestoreCommandForRetry(string payload, IServiceProvider? executionServices = null);
}

internal static class QueueRetryPayload
{
    internal static object? Restore(string payload, IQueueCommandCodec codec, IEncrypter? encrypter, IServiceProvider? services)
    {
        using var json = JsonDocument.Parse(payload);
        var data = json.RootElement.GetProperty("data"); var body = data.GetProperty("command").GetString()!;
        if (data.TryGetProperty("commandEncrypted", out var encrypted) && encrypted.ValueKind == JsonValueKind.True) body = QueueCommandEncryption.Decrypt(body, encrypter);
        if (!codec.TryDecode(body, out var snapshot)) return null;
        return snapshot is IServiceAwareQueueCommandSnapshot scoped && services is not null ? scoped.Restore(services) : snapshot!.Restore();
    }
}

public partial class DatabaseQueue : IQueueRetryCommandRestorer
{
    public object? RestoreCommandForRetry(string payload, IServiceProvider? executionServices = null) =>
        QueueRetryPayload.Restore(payload, CommandCodec, executionServices?.GetService<IEncrypter>() ?? services?.GetService<IEncrypter>() ?? encrypter, executionServices ?? services);
}

public sealed partial class SqsQueue : IQueueRetryCommandRestorer
{
    public object? RestoreCommandForRetry(string payload, IServiceProvider? executionServices = null) =>
        QueueRetryPayload.Restore(payload, CommandCodec, (executionServices ?? services)?.GetService<IEncrypter>(), executionServices ?? services);
}
