using System.Text.Json;
using LaravelDotnet.Bus;

namespace LaravelDotnet.Queue;

public sealed partial class RegisteredQueueCommandCodec
{
    private sealed record QueueableState(string? Connection, string? Queue, DelayState? Delay, bool? AfterCommit,
        string? ChainConnection, string? ChainQueue, string? MessageGroup, string UniqueLockOwner, string DebounceOwner,
        string[] ExplicitOptions, JsonElement[] Chained, string[]? CatchCallbacks, DeduplicatorState? Deduplicator);
    private sealed record DeduplicatorState(string Name, JsonElement State);
    private sealed record DelayState(string Kind, JsonElement Value);
    private QueueableState CaptureQueueable(Queueable command, int depth, bool json) => new(command.Connection, command.Queue,
        EncodeDelay(command.Delay), command.AfterCommit, command.ChainConnection, command.ChainQueue, command.MessageGroup,
        command.UniqueLockOwner, command.DebounceOwner, command.ExplicitOptions(), command.Chained.Select(snapshot =>
        {
            using var json = JsonDocument.Parse(Capture(snapshot.Restore(), depth + 1).Body);
            return json.RootElement.Clone();
        }).ToArray(), EncodeCatchCallbacks(command.ChainCatchCallbacks, json), EncodeDeduplicator(command.Deduplicator, json && command is not IDurableQueueCallbackCommand));
    private static DeduplicatorState? EncodeDeduplicator(Delegate? callback, bool json)
    {
        if (callback is null) return null;
        if (callback.GetInvocationList().Length == 1 && callback.Target is NamedQueueDeduplicator named && callback.Method.Name == nameof(NamedQueueDeduplicator.Invoke)) return new(named.Name, named.State);
        if (json) throw new InvalidOperationException("Durable deduplicator callbacks require QueueDeduplicators.Named or an explicit application schema.");
        return null;
    }
    private static string[]? EncodeCatchCallbacks(Delegate[] callbacks, bool json)
    {
        var names = new List<string>();
        foreach (var callback in callbacks)
        {
            if (callback.GetInvocationList().Length == 1 && callback.Target is NamedChainCatchCallback named && callback.Method.Name == nameof(NamedChainCatchCallback.Invoke)) names.Add(named.Name);
            else if (json) throw new InvalidOperationException("Durable chain catch callbacks require registered names or an explicit application schema.");
            else return null;
        }
        return names.ToArray();
    }
    private void RestoreQueueable(Queueable command, JsonElement state)
    {
        var saved = state.Deserialize<QueueableState>() ?? throw new InvalidDataException("Missing durable queue options.");
        command.Connection = saved.Connection; command.Queue = saved.Queue; command.Delay = DecodeDelay(saved.Delay); command.AfterCommit = saved.AfterCommit;
        command.ChainConnection = saved.ChainConnection; command.ChainQueue = saved.ChainQueue; command.MessageGroup = saved.MessageGroup;
        command.UniqueLockOwner = saved.UniqueLockOwner; command.DebounceOwner = saved.DebounceOwner;
        if (saved.CatchCallbacks is not null) command.ChainCatchCallbacks = saved.CatchCallbacks.Select(name => (Delegate)ChainCatchCallback.Named(name)).ToArray();
        if (saved.Deduplicator is { } deduplicator) command.Deduplicator = QueueDeduplicators.Named(deduplicator.Name, deduplicator.State);
        command.RestoreExplicitOptions(saved.ExplicitOptions); command.Chained = saved.Chained.Select(body => Decode(body.GetRawText())).ToArray();
    }
    private static DelayState? EncodeDelay(object? value) => value is null ? null : new(value switch
    {
        string => "string", bool => "bool", byte => "byte", sbyte => "sbyte", short => "short", ushort => "ushort", int => "int", uint => "uint",
        long => "long", ulong => "ulong", float => "float", double => "double", decimal => "decimal", DateTime => "date", DateTimeOffset => "offset", TimeSpan => "span",
        _ => throw new InvalidOperationException("The queue delay requires a supported scalar, date or TimeSpan."),
    }, JsonSerializer.SerializeToElement(value, value.GetType()));
    private static object? DecodeDelay(DelayState? delay) => delay?.Kind switch
    {
        null => null, "string" => delay.Value.GetString(), "bool" => delay.Value.GetBoolean(), "byte" => delay.Value.GetByte(), "sbyte" => delay.Value.GetSByte(),
        "short" => delay.Value.GetInt16(), "ushort" => delay.Value.GetUInt16(), "int" => delay.Value.GetInt32(), "uint" => delay.Value.GetUInt32(),
        "long" => delay.Value.GetInt64(), "ulong" => delay.Value.GetUInt64(), "float" => delay.Value.GetSingle(), "double" => delay.Value.GetDouble(), "decimal" => delay.Value.GetDecimal(),
        "date" => delay.Value.GetDateTime(), "offset" => delay.Value.GetDateTimeOffset(), "span" => delay.Value.Deserialize<TimeSpan>(),
        _ => throw new InvalidDataException("Unknown durable queue delay kind."),
    };
}
