namespace LaravelDotnet.Queue.Middleware;

public sealed class FailOnException : IQueueMiddleware
{
    private readonly Func<Exception, object, bool> callback;
    public FailOnException(Func<Exception, object, bool> callback) { ArgumentNullException.ThrowIfNull(callback); this.callback = callback; }
    public FailOnException(params Type[] exceptions)
    {
        ArgumentNullException.ThrowIfNull(exceptions); var types = exceptions.ToArray();
        if (types.Any(type => type is null || !typeof(Exception).IsAssignableFrom(type))) throw new ArgumentException("Exception filters must contain exception types.", nameof(exceptions));
        callback = (error, _) => types.Any(type => type.IsInstanceOfType(error));
    }
    public async ValueTask<object?> HandleAsync(object command, QueueNext next)
    {
        try { return await next(command).ConfigureAwait(false); }
        catch (Exception error)
        {
            if (callback(error, command))
            {
                if (command is not IInteractsWithQueue job) throw new InvalidOperationException("FailOnException middleware requires a command implementing IInteractsWithQueue.");
                job.Fail(error);
            }
            throw;
        }
    }
}
