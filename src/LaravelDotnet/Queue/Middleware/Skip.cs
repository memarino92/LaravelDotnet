namespace LaravelDotnet.Queue.Middleware;

public sealed class Skip(bool skip = false) : IQueueMiddleware
{
    public static Skip When(bool condition) => new(condition);
    public static Skip When(Func<bool> condition) { ArgumentNullException.ThrowIfNull(condition); return new(condition()); }
    public static Skip Unless(bool condition) => new(!condition);
    public static Skip Unless(Func<bool> condition) { ArgumentNullException.ThrowIfNull(condition); return new(!condition()); }
    public ValueTask<object?> HandleAsync(object command, QueueNext next) => skip ? ValueTask.FromResult<object?>(false) : next(command);
}
