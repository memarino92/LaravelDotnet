namespace LaravelDotnet.Queue.Middleware;

public sealed class Release(bool release = false, long releaseAfter = 0) : IQueueMiddleware
{
    public static Release When(bool condition, long releaseAfter = 0) => new(condition, releaseAfter);
    public static Release When(Func<bool> condition, long releaseAfter = 0) { ArgumentNullException.ThrowIfNull(condition); return new(condition(), releaseAfter); }
    public static Release Unless(bool condition, long releaseAfter = 0) => new(!condition, releaseAfter);
    public static Release Unless(Func<bool> condition, long releaseAfter = 0) { ArgumentNullException.ThrowIfNull(condition); return new(!condition(), releaseAfter); }
    public ValueTask<object?> HandleAsync(object command, QueueNext next)
    {
        if (!release) return next(command);
        if (command is not IInteractsWithQueue job) throw new InvalidOperationException("Release middleware requires a command implementing IInteractsWithQueue.");
        job.Release(releaseAfter); return ValueTask.FromResult<object?>(null);
    }
}
