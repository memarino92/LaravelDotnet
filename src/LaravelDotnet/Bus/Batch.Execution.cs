using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Bus;

public partial class Batch
{
    [NonSerialized] private readonly IServiceProvider? services;
    internal IServiceProvider RuntimeServices => services ?? throw new InvalidOperationException("This batch has no runtime service provider.");
    public virtual Batch Add(object? jobs)
    {
        var provider = services ?? throw new InvalidOperationException("Adding jobs requires a runtime service provider.");
        var commands = new List<object>(); long count = 0;
        foreach (var value in PendingBatch.Wrap(jobs))
        {
            if (value is Array chain)
            {
                var prepared = chain.Cast<object>().Select(Queueable.AsCommand).ToArray();
                foreach (var item in prepared) { if (item is not IBatchable batchable) throw new InvalidOperationException("Batched chains require IBatchable commands."); batchable.WithBatchId(Id); }
                if (prepared.FirstOrDefault() is not Queueable first) throw new InvalidOperationException("A batched chain requires a Queueable head.");
                if (Options.GetValueOrDefault("queue") is { } queue) first.AllOnQueue(queue);
                if (Options.GetValueOrDefault("connection") is { } connection) first.AllOnConnection(connection);
                first.Chain(prepared.Skip(1)); commands.Add(first); count = checked(count + prepared.Length);
            }
            else
            {
                var command = value is PendingBatch pending ? new ChainedBatch(pending) : Queueable.AsCommand(value!);
                if (command is not IBatchable batchable) throw new InvalidOperationException("Batch jobs require IBatchable.");
                batchable.WithBatchId(Id); commands.Add(command); count = checked(count + 1);
            }
        }
        Repository.Transaction(() =>
        {
            Repository.IncrementTotalJobs(Id, count);
            provider.GetRequiredService<BusDispatcher>().ResolveQueue((string?)Options.GetValueOrDefault("connection")).Bulk(commands, (string?)Options.GetValueOrDefault("queue")); return 0;
        });
        return Fresh()!;
    }
    public virtual UpdatedBatchJobCounts? DecrementPendingJobs(string jobId) => Repository.DecrementPendingJobs(Id, jobId);
    public virtual UpdatedBatchJobCounts IncrementFailedJobs(string jobId) => Repository.IncrementFailedJobs(Id, jobId);
    public virtual void RecordSuccessfulJob(string jobId)
    {
        var counts = DecrementPendingJobs(jobId)!;
        if (IsFirst(counts)) Dispatch(new Events.BatchStarted(this));
        if (HasProgressCallbacks()) InvokeCallbacks("progress");
        if (counts.PendingJobs == 0) { Repository.MarkAsFinished(Id); Dispatch(new Events.BatchFinished(Fresh() ?? this)); }
        if (counts.PendingJobs == 0 && HasThenCallbacks()) InvokeCallbacks("then");
        if (counts.AllJobsHaveRanExactlyOnce() && HasFinallyCallbacks()) InvokeCallbacks("finally");
    }
    public virtual void RecordFailedJob(string jobId, Exception? error)
    {
        var counts = IncrementFailedJobs(jobId); if (IsFirst(counts)) Dispatch(new Events.BatchStarted(this));
        if (counts.FailedJobs == 1 && !AllowsFailures()) Cancel(error);
        if (AllowsFailures()) { if (HasProgressCallbacks()) InvokeCallbacks("progress", error); if (HasFailureCallbacks()) InvokeCallbacks("failure", error); }
        if (counts.FailedJobs == 1 && HasCatchCallbacks()) InvokeCallbacks("catch", error);
        if (counts.AllJobsHaveRanExactlyOnce() && HasFinallyCallbacks()) InvokeCallbacks("finally");
    }
    private bool IsFirst(UpdatedBatchJobCounts counts) => checked(TotalJobs - counts.PendingJobs + counts.FailedJobs) == 1;
    private void InvokeCallbacks(string key, Exception? error = null)
    {
        var fresh = Fresh(); foreach (var callback in PendingBatch.Wrap(Options.GetValueOrDefault(key)).Cast<Delegate>()) BatchCallbacks.InvokeSafely(callback, fresh!, error, services);
    }
    private void Dispatch(object message) => services?.GetService<EventDispatcher>()?.DispatchEvent(message);
}
