using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

internal static class QueuePayloadHooks
{
    private static readonly AsyncLocal<QueuePayloadHook[]?> Hooks = new();
    internal static void Register(QueuePayloadHook? callback) => Hooks.Value = callback is null ? [] : [.. Hooks.Value ?? [], callback];
    internal static void Apply(string? connection, string? queue, Dictionary<string, object?> payload)
    {
        foreach (var hook in Hooks.Value ?? []) foreach (var (key, value) in hook(connection, queue, Arr.CopyMap(payload))) payload[key] = value;
    }
}
