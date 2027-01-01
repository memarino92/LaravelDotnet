using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Reflection;
using LaravelDotnet.Bus;

namespace LaravelDotnet.Queue;

public interface IQueueCommandCodecProvider { IQueueCommandCodec CommandCodec { get; } }

public interface IQueueCommandCodec : IQueueCommandSerializer
{
    IQueueCommandSnapshot Decode(string body);
    bool TryDecode(string body, out IQueueCommandSnapshot? snapshot) { snapshot = Decode(body); return true; }
}

/// <summary>Durable, application-registered command schemas with stable aliases.</summary>
public sealed partial class RegisteredQueueCommandCodec : IQueueCommandCodec
{
    private sealed record Schema(string Alias, Type Type, Func<object, int, JsonElement> Write, Func<JsonElement, object> Read, bool Json);
    private readonly Lock gate = new();
    private readonly Dictionary<string, Schema> aliases = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, Schema> types = [];
    public RegisteredQueueCommandCodec Register<T>(string alias, Func<T, JsonElement> encode, Func<JsonElement, T> decode) where T : class => RegisterSchema(alias, encode, decode, false);
    private RegisteredQueueCommandCodec RegisterSchema<T>(string alias, Func<T, JsonElement> encode, Func<JsonElement, T> decode, bool json) where T : class
    {
        if (alias == ChainedBatchAlias) throw new InvalidOperationException("This alias is reserved for the framework chained-batch schema.");
        ArgumentException.ThrowIfNullOrWhiteSpace(alias); ArgumentNullException.ThrowIfNull(encode); ArgumentNullException.ThrowIfNull(decode);
        var schema = new Schema(alias, typeof(T), (value, _) => encode((T)value), value => decode(value) ?? throw new InvalidOperationException("A command decoder returned null."), json);
        lock (gate)
        {
            if (aliases.ContainsKey(alias) || types.ContainsKey(typeof(T))) throw new InvalidOperationException("The command alias or type is already registered.");
            aliases.Add(alias, schema); types.Add(typeof(T), schema);
        }
        return this;
    }
    public RegisteredQueueCommandCodec RegisterJson<T>(string alias, JsonSerializerOptions? options = null) where T : class
    {
        var configuration = options is null ? new JsonSerializerOptions() : new JsonSerializerOptions(options); configuration.TypeInfoResolver = (configuration.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver()).WithAddedModifier(info =>
        {
            for (var index = info.Properties.Count - 1; index >= 0; index--)
                if (info.Properties[index].AttributeProvider is PropertyInfo { DeclaringType: { } owner, Name: nameof(Queueable.Chained) or nameof(Queueable.ChainCatchCallbacks) or nameof(Queueable.Deduplicator) } && owner == typeof(Queueable)) info.Properties.RemoveAt(index);
        });
        QueueJson.ConfigureStrings(configuration);
        configuration.MakeReadOnly(populateMissingResolver: true);
        return RegisterSchema<T>(alias, value => JsonSerializer.SerializeToElement(value, configuration), value => value.Deserialize<T>(configuration) ?? throw new InvalidOperationException("The command JSON decoded to null."), true);
    }
    public IQueueCommandSnapshot Capture(object command) => Capture(command, 0);
    private IQueueCommandSnapshot Capture(object command, int depth)
    {
        if (depth > 64) throw new InvalidOperationException("A durable command chain exceeds the supported nesting depth.");
        ArgumentNullException.ThrowIfNull(command); Schema schema;
        lock (gate) schema = types.GetValueOrDefault(command.GetType()) ?? (command is ChainedBatch ? chainedBatchSchema : throw new InvalidOperationException("No durable schema is registered for " + command.GetType().FullName + "."));
        if (schema.Json && command is IDurableQueueCallbackCommand callbacks) callbacks.ValidateDurableCallbacks();
        if (schema.Json && command is Queueable queueable && command is not IDurableQueueCallbackCommand) EncodeDeduplicator(queueable.Deduplicator, true);
        var body = QueueJson.SerializeCommand(new { format = "laraveldotnet-command-v1", alias = schema.Alias, data = schema.Write(command, depth), queueable = command is Queueable options ? CaptureQueueable(options, depth, schema.Json) : null });
        return new Snapshot(this, schema, body);
    }
    public IQueueCommandSnapshot Decode(string body)
    {
        using var json = JsonDocument.Parse(body); var root = json.RootElement;
        if (root.GetProperty("format").GetString() != "laraveldotnet-command-v1") throw new InvalidOperationException("Unsupported durable command format.");
        var alias = root.GetProperty("alias").GetString() ?? throw new InvalidOperationException("A durable command alias is required.");
        root.GetProperty("data"); Schema schema;
        lock (gate) schema = aliases.GetValueOrDefault(alias) ?? (alias == ChainedBatchAlias ? chainedBatchSchema : throw new InvalidOperationException("Unknown durable command alias: " + alias));
        return new Snapshot(this, schema, body);
    }
    public bool TryDecode(string body, out IQueueCommandSnapshot? snapshot)
    {
        using var json = JsonDocument.Parse(body); var root = json.RootElement;
        if (root.GetProperty("format").GetString() != "laraveldotnet-command-v1") throw new InvalidOperationException("Unsupported durable command format.");
        var alias = root.GetProperty("alias").GetString() ?? throw new InvalidOperationException("A durable command alias is required.");
        root.GetProperty("data"); Schema? schema;
        lock (gate) schema = aliases.GetValueOrDefault(alias) ?? (alias == ChainedBatchAlias ? chainedBatchSchema : null);
        snapshot = schema is null ? null : new Snapshot(this, schema, body);
        return snapshot is not null;
    }
    private sealed class Snapshot(RegisteredQueueCommandCodec codec, Schema schema, string body) : IQueueCommandSnapshot
    {
        public Type CommandType => schema.Type;
        public string Body => body;
        public object Restore()
        {
            using var json = JsonDocument.Parse(body); var command = schema.Read(json.RootElement.GetProperty("data").Clone());
            if (command.GetType() != schema.Type) throw new InvalidOperationException("The command decoder returned a different registered type.");
            if (command is Queueable options && json.RootElement.TryGetProperty("queueable", out var state) && state.ValueKind != JsonValueKind.Null) codec.RestoreQueueable(options, state);
            return command;
        }
    }
}
