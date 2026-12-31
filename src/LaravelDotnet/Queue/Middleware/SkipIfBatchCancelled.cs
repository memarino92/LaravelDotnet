using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Bus;

namespace LaravelDotnet.Queue.Middleware;

public sealed class SkipIfBatchCancelled : IQueueMiddlewareWithServices
{
    public async ValueTask<object?> HandleAsync(object command, QueueNext next, IServiceProvider services)
    {
        Batch? batch;
        if (command.GetType().GetMethod("Batch", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes) is { } method)
        {
            try { batch = (Batch?)method.Invoke(command, null); }
            catch (TargetInvocationException error) when (error.InnerException is not null)
            { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        else batch = command is IBatchable batchable ? batchable.Batch(services) : null;
        if (batch?.Cancelled() is true) return null;
        await next(command).ConfigureAwait(false);
        return null;
    }
}
