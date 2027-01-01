using System.Text.Json;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Bus;

internal static class DurableBatchContinuation
{
    internal const string ResumeName = "laraveldotnet.chain.resume.v1";
    internal const string CatchName = "laraveldotnet.chain.catch.v1";
    private sealed record ResumeState(string? Connection, string Command);
    internal static void Attach(ChainedBatch command, PendingBatch pending, IQueueCommandCodec codec, IServiceProvider services)
    {
        if (command.ChainCatchCallbacks.Length > 0)
        {
            var names = command.ChainCatchCallbacks.Select(callback => callback.GetInvocationList().Length == 1 && callback.Target is NamedChainCatchCallback named && callback.Method.Name == nameof(NamedChainCatchCallback.Invoke)
                ? named.Name : throw new InvalidOperationException("Durable chained batches require named chain catch callbacks.")).ToArray();
            pending.WithOption(CatchName, JsonSerializer.Serialize(names)).Catch(BatchCallback.Named(CatchName));
        }
        if (command.PrepareNextJobInChain(services) is { } next)
        {
            var state = new ResumeState(command.Job?.ConnectionName ?? command.Connection, codec.Capture(next).Body);
            pending.WithOption(ResumeName, JsonSerializer.Serialize(state)).Finally(BatchCallback.Named(ResumeName)); command.Chained = [];
        }
    }
    internal static void Resume(Batch batch)
    {
        if (batch.Cancelled()) return;
        var state = JsonSerializer.Deserialize<ResumeState>(State(batch, ResumeName)) ?? throw new InvalidDataException("Missing batch chain continuation.");
        var services = batch.RuntimeServices;
        var codec = (services.GetService<QueueManager>()?.Connection(state.Connection) as IQueueCommandCodecProvider)?.CommandCodec ?? services.GetService<IQueueCommandCodec>()
            ?? throw new InvalidOperationException("The batch continuation requires a durable queue command codec.");
        var snapshot = codec.Decode(state.Command); var next = snapshot is IServiceAwareQueueCommandSnapshot scoped ? scoped.Restore(services) : snapshot.Restore();
        services.GetRequiredService<BusDispatcher>().Dispatch(next);
    }
    internal static void Catch(Batch batch, Exception? error)
    {
        if (batch.AllowsFailures()) return;
        foreach (var name in JsonSerializer.Deserialize<string[]>(State(batch, CatchName)) ?? throw new InvalidDataException("Missing batch chain catch callbacks."))
            Queueable.InvokeChainCatchCallback(ChainCatchCallback.Named(name), error, batch.RuntimeServices);
    }
    private static string State(Batch batch, string key) => batch.Options.GetValueOrDefault(key) as string ?? throw new InvalidDataException("Missing durable batch callback state.");
}
