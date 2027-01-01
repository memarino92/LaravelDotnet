using System.Text.Json;
using LaravelDotnet.Bus;

namespace LaravelDotnet.Queue;

public sealed partial class RegisteredQueueCommandCodec
{
    private const string ChainedBatchAlias = "laraveldotnet.chained-batch-v1";
    private readonly Schema chainedBatchSchema;
    public RegisteredQueueCommandCodec() => chainedBatchSchema = new(ChainedBatchAlias, typeof(ChainedBatch),
        (command, depth) => EncodeBatch((ChainedBatch)command, depth), DecodeBatch, true);
    private sealed record BatchEntry(JsonElement? Command, BatchEntry[]? Chain);
    private sealed record BatchState(string Name, BatchEntry[] Jobs, string Options, string? BatchId);
    private JsonElement EncodeBatch(ChainedBatch batch, int depth) => JsonSerializer.SerializeToElement(new BatchState(batch.Name,
        batch.Jobs.Select(job => EncodeEntry(job, depth + 1)).ToArray(), Convert.ToBase64String(new PhpBatchOptionsSerializer().Serialize(batch.Options)), batch.BatchId));
    private BatchEntry EncodeEntry(object job, int depth)
    {
        if (depth > 64) throw new InvalidOperationException("A durable batch exceeds the supported nesting depth.");
        if (job is Array chain) return new(null, chain.Cast<object>().Select(item => EncodeEntry(item, depth + 1)).ToArray());
        using var json = JsonDocument.Parse(Capture(Queueable.AsCommand(job), depth).Body); return new(json.RootElement.Clone(), null);
    }
    private object DecodeBatch(JsonElement json)
    {
        var state = json.Deserialize<BatchState>() ?? throw new InvalidDataException("Missing chained-batch state.");
        var options = new PhpBatchOptionsSerializer().Deserialize(Convert.FromBase64String(state.Options)).ToDictionary(StringComparer.Ordinal);
        return new ChainedBatch(state.Jobs.Select(DecodeEntry).ToArray(), state.Name, options, state.BatchId, this);
    }
    private object DecodeEntry(BatchEntry entry) => entry.Chain is { } chain ? chain.Select(DecodeEntry).ToArray()
        : Decode((entry.Command ?? throw new InvalidDataException("Missing durable batch command.")).GetRawText()).Restore();
}
